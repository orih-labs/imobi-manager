using ImobiManager.Api.Common;
using ImobiManager.Api.Data;
using ImobiManager.Api.Domain;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using Npgsql;

namespace ImobiManager.Api.Notificacoes;

/// <summary>SMTP configurável. Ativo=false (padrão em dev/testes) apenas registra o disparo.</summary>
public class SmtpOptions
{
    public bool Ativo { get; set; } = false;
    public string Host { get; set; } = string.Empty;
    public int Porta { get; set; } = 587;
    public string Usuario { get; set; } = string.Empty;
    public string Senha { get; set; } = string.Empty;
    public string Remetente { get; set; } = "nao-responder@imobiliaria.local";
}

/// <summary>E-mail pronto para envio (templates puros, testáveis).</summary>
public record NotificacaoEmail(string Destinatario, string Assunto, string Corpo);

/// <summary>
/// B4 — Notificações de vencimento (3 dias) e atraso (com encargos moratórios),
/// disparadas diariamente pelo Hangfire (08:00) ou manualmente pela equipe.
/// </summary>
public class NotificacaoService(AppDbContext db, IOptions<SmtpOptions> smtp, ILogger<NotificacaoService> logger, IBusinessClock clock)
{
    private const int SmtpTimeoutMs = 15_000;

    public async Task<(int Vencendo, int Atrasadas, int Enviadas, int FailedClaims)> DispararDiarioAsync()
    {
        var hoje = clock.Today;
        var limite = hoje.AddDays(3);

        var mensalidades = await db.Mensalidades.AsNoTracking()
            .Where(m => m.Contrato!.Status == ContratoStatus.Ativo
                && (m.Status == MensalidadeStatus.Pendente || m.Status == MensalidadeStatus.Atrasado)
                && ((m.Status == MensalidadeStatus.Pendente && m.Vencimento >= hoje && m.Vencimento <= limite)
                    || m.Status == MensalidadeStatus.Atrasado))
            .Select(m => new
            {
                m.Id, m.Vencimento, m.Status, m.ValorAluguel, m.ValorCondominio, m.ValorIptu,
                Locatarios = m.Contrato!.Partes!
                    .Where(p => p.Papel == PartePapel.Locatario && p.Pessoa!.Email != null)
                    .Select(p => new Destinatario(p.PessoaId, p.Pessoa!.Nome, p.Pessoa.Email!))
                    .ToList(),
                Endereco = m.Contrato.Imovel!.Logradouro + ", " + m.Contrato.Imovel.Numero,
                Numero = m.Contrato.Numero,
            })
            .ToListAsync();

        var vencendo = mensalidades.Where(m => m.Status == MensalidadeStatus.Pendente).ToList();
        var atrasadas = mensalidades.Where(m => m.Status == MensalidadeStatus.Atrasado).ToList();

        var deliveredToday = (await db.NotificationLogs.AsNoTracking()
                .Where(l => l.Date == hoje)
                .Select(l => new { l.MensalidadeId, l.PessoaId, l.Type })
                .ToListAsync())
            .Select(l => (l.MensalidadeId, l.PessoaId, l.Type))
            .ToHashSet();

        var enviadas = 0;
        var failedClaims = 0;
        SmtpClient? cliente = null;

        try
        {
            foreach (var m in vencendo)
            {
                var (sent, failed, ativo) = await ProcessarMensalidadeAsync(
                    m.Id, NotificationType.Vencimento, hoje, deliveredToday, m.Locatarios,
                    loc => TemplateVencimento(loc.Email, loc.Nome, m.Endereco!,
                        m.Vencimento, m.ValorAluguel + m.ValorCondominio + m.ValorIptu),
                    cliente);
                cliente = ativo;
                enviadas += sent;
                failedClaims += failed;
            }

            foreach (var m in atrasadas)
            {
                var (sent, failed, ativo) = await ProcessarMensalidadeAsync(
                    m.Id, NotificationType.Atraso, hoje, deliveredToday, m.Locatarios,
                    loc => TemplateAtraso(loc.Email, loc.Nome, m.Endereco!,
                        m.Vencimento, m.ValorAluguel + m.ValorCondominio + m.ValorIptu, hoje),
                    cliente);
                cliente = ativo;
                enviadas += sent;
                failedClaims += failed;
            }
        }
        finally
        {
            if (cliente is not null)
            {
                try
                {
                    if (cliente.IsConnected) await cliente.DisconnectAsync(true);
                }
                catch { /* best effort disconnect */ }
                cliente.Dispose();
            }
        }

        logger.LogInformation(
            "Notificações: {Vencendo} a vencer, {Atrasadas} atrasadas, {Enviadas} e-mails entregues.",
            vencendo.Count, atrasadas.Count, enviadas);

        return (vencendo.Count, atrasadas.Count, enviadas, failedClaims);
    }

    private sealed record Destinatario(int PessoaId, string Nome, string Email);

    private async Task<(int Enviadas, int FailedClaims, SmtpClient? Client)> ProcessarMensalidadeAsync(
        int mensalidadeId,
        NotificationType type,
        DateOnly hoje,
        HashSet<(int MensalidadeId, int PessoaId, NotificationType Type)> deliveredToday,
        IEnumerable<Destinatario> locatarios,
        Func<Destinatario, NotificacaoEmail> buildEmail,
        SmtpClient? cliente)
    {
        // Preserve legacy deduplication for rows migrated with sentinel PessoaId = 0.
        if (deliveredToday.Contains((mensalidadeId, 0, type)))
            return (0, 0, cliente);

        var enviadas = 0;
        var failedClaims = 0;
        var destinatarios = locatarios
            .Where(l => EmailValidator.IsSingleAddress(l.Email))
            .DistinctBy(l => l.Email.Trim().ToLowerInvariant());

        foreach (var loc in destinatarios)
        {
            if (deliveredToday.Contains((mensalidadeId, loc.PessoaId, type))) continue;
            var claim = await TryClaimAsync(mensalidadeId, loc.PessoaId, type, hoje);
            if (claim is null) continue;
            var (ok, ativo) = await EnviarAsync(buildEmail(loc), cliente);
            cliente = ativo;
            if (ok)
                enviadas++;
            else if (!await ReleaseClaimAsync(claim))
                failedClaims++;
        }

        return (enviadas, failedClaims, cliente);
    }

    internal async Task<NotificationLog?> TryClaimAsync(int mensalidadeId, int pessoaId, NotificationType type, DateOnly date)
    {
        var log = new NotificationLog { MensalidadeId = mensalidadeId, PessoaId = pessoaId, Type = type, Date = date };
        db.NotificationLogs.Add(log);
        try
        {
            await db.SaveChangesAsync();
            return log;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_notification_logs_MensalidadeId_PessoaId_Type_Date"
        })
        {
            db.Entry(log).State = EntityState.Detached;
            return null;
        }
    }

    // ponytail: claim-before-send is at-most-once; a crash after the claim skips that notice until the next day.
    internal async Task<bool> ReleaseClaimAsync(NotificationLog log)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            db.NotificationLogs.Remove(log);
            try
            {
                await db.SaveChangesAsync();
                return true;
            }
            catch (Exception ex)
            {
                db.Entry(log).State = EntityState.Detached;
                if (attempt == 1)
                    logger.LogError(ex, "Falha ao liberar claim de notificação {NotificationLogId}.", log.Id);
            }
        }
        return false;
    }

    private async Task<(bool Ok, SmtpClient? Client)> EnviarAsync(NotificacaoEmail email, SmtpClient? cliente)
    {
        if (!EmailValidator.IsSingleAddress(email.Destinatario))
        {
            logger.LogWarning("Notificação ignorada: destinatário inválido.");
            return (false, cliente);
        }

        var opts = smtp.Value;
        if (!opts.Ativo)
        {
            logger.LogInformation("SMTP inativo — simulação: '{Assunto}'", email.Assunto);
            return (false, cliente);
        }

        try
        {
            if (cliente is null || !cliente.IsConnected)
            {
                cliente?.Dispose();
                cliente = new SmtpClient { Timeout = SmtpTimeoutMs };
                var tls = opts.Porta == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
                await cliente.ConnectAsync(opts.Host, opts.Porta, tls);
                if (!string.IsNullOrEmpty(opts.Usuario))
                    await cliente.AuthenticateAsync(opts.Usuario, opts.Senha);
            }

            var mensagem = new MimeMessage();
            mensagem.From.Add(MailboxAddress.Parse(opts.Remetente));
            mensagem.To.Add(MailboxAddress.Parse(email.Destinatario));
            mensagem.Subject = email.Assunto;
            mensagem.Body = new TextPart("plain") { Text = email.Corpo };

            await cliente.SendAsync(mensagem);
            return (true, cliente);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao enviar notificação '{Assunto}'", email.Assunto);
            try { cliente?.Dispose(); } catch { /* ignore */ }
            return (false, null);
        }
    }

    // -------------------------------------------------------------- templates (puros, testáveis)

    public static NotificacaoEmail TemplateVencimento(
        string destinatario, string nome, string endereco, DateOnly vencimento, decimal valorTotal)
    {
        var assunto = $"Lembrete: aluguel vence em {vencimento:dd/MM/yyyy}";
        var corpo =
            $"Olá, {nome}!\n\n" +
            $"Este é um lembrete de que o aluguel do imóvel em {endereco} vence em {vencimento:dd/MM/yyyy}.\n" +
            $"Valor total (aluguel + encargos): {Formato.Brl(valorTotal)}.\n\n" +
            "Se já tiver efetuado o pagamento, desconsidere esta mensagem.\n\n" +
            "Atenciosamente,\nAdministração de locação";
        return new NotificacaoEmail(destinatario, assunto, corpo);
    }

    public static NotificacaoEmail TemplateAtraso(
        string destinatario, string nome, string endereco, DateOnly vencimento, decimal valorTotal, DateOnly hoje)
    {
        var (_, multa, juros) = Mora.Calcular(vencimento, valorTotal, hoje);
        var dias = Mora.DiasAtraso(vencimento, hoje);

        var assunto = $"Aviso: aluguel em atraso desde {vencimento:dd/MM/yyyy}";
        var corpo =
            $"Olá, {nome}!\n\n" +
            $"Identificamos que o aluguel do imóvel em {endereco}, com vencimento em {vencimento:dd/MM/yyyy}, " +
            $"permanece em aberto há {dias} dia(s).\n\n" +
            $"Valor original: {Formato.Brl(valorTotal)}\n" +
            $"Multa moratória (10%): {Formato.Brl(multa)}\n" +
            $"Juros de mora (1%/mês pro rata die, {dias} dias): {Formato.Brl(juros)}\n" +
            $"Total devido: {Formato.Brl(valorTotal + multa + juros)}\n\n" +
            "Regularize o quanto antes para evitar cobranças adicionais. Em caso de dúvida, fale com nossa equipe.\n\n" +
            "Atenciosamente,\nAdministração de locação";
        return new NotificacaoEmail(destinatario, assunto, corpo);
    }
}
