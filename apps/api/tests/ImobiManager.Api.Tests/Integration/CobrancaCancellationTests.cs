using System.Net;
using System.Text.Json;
using ImobiManager.Api.Boletos;
using ImobiManager.Api.Common;
using ImobiManager.Api.Data;
using ImobiManager.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ImobiManager.Api.Tests.Integration;

/// <summary>
/// Open charges must be cancelled whenever their installment is re-emitted,
/// adjusted, topped up by renewal, or cancelled by termination.
/// </summary>
public class CobrancaCancellationTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _api;

    public CobrancaCancellationTests(ApiFixture api)
    {
        _api = api;
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    [Fact]
    public async Task Lifecycle_Events_Cancel_Open_Charges()
    {
        var financeiro = await _api.ClienteAdminAsync();
        var hoje = new BusinessClock(TimeProvider.System).Today;
        var compAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        var inicio = compAtual.AddMonths(-13);
        var fimInicial = compAtual.AddMonths(2).AddDays(14);

        var criar = await financeiro.PostAsync("/api/contratos", ApiFixture.Json(new
        {
            imovelId = 2,
            dataInicio = Iso(inicio),
            dataFim = Iso(fimInicial),
            diaVencimento = 10,
            valorAluguel = 1000m,
            valorCondominio = 0m,
            valorIptu = 0m,
            taxaAdministracaoPercentual = 8m,
            garantia = "fiador",
            indiceReajuste = "igpm",
            multaRescisoriaAluguais = 3,
            partes = new[]
            {
                new { pessoaId = 3, papel = "locatario" },
                new { pessoaId = 5, papel = "fiador" },
            },
            clausulaIds = new[] { 1, 2, 3, 4, 5, 6, 7, 8 },
            clausulasExtras = "Pets permitidos.",
        }));
        Assert.Equal(HttpStatusCode.Created, criar.StatusCode);
        var contratoId = (await ApiFixture.LerJsonAsync(criar)).GetProperty("id").GetInt32();

        async Task<JsonElement> MensalidadeId(DateOnly comp)
        {
            var lista = await ApiFixture.GetJsonAsync(financeiro,
                $"/api/mensalidades?contratoId={contratoId}&tamanho=100");
            return lista.GetProperty("items").EnumerateArray()
                .Single(m => m.GetProperty("competencia").GetString() == Iso(comp))
                .GetProperty("id");
        }

        async Task<int> Emitir(DateOnly comp)
        {
            var id = (await MensalidadeId(comp)).GetInt32();
            var resposta = await financeiro.PostAsync($"/api/mensalidades/{id}/cobranca",
                ApiFixture.Json(new { via = "boleto" }));
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
            return id;
        }

        async Task AssertStatus(int mensalidadeId, string status)
        {
            var cobrancas = await ApiFixture.GetJsonAsync(financeiro,
                $"/api/mensalidades/{mensalidadeId}/cobrancas");
            Assert.Equal(status, cobrancas[0].GetProperty("status").GetString());
        }

        var fev = compAtual.AddMonths(2);

        // Adjustment cancels charges of every updated installment.
        var fevId = await Emitir(fev);
        var reajuste = await financeiro.PostAsync($"/api/contratos/{contratoId}/reajustar",
            ApiFixture.Json(new { competencia = Iso(inicio.AddMonths(12)), percentual = 10m }));
        Assert.Equal(HttpStatusCode.OK, reajuste.StatusCode);
        await AssertStatus(fevId, "cancelada");

        // Renewal tops up the boundary installment and cancels its open charge.
        await Emitir(fev);
        var renovar = await financeiro.PostAsync($"/api/contratos/{contratoId}/renovar",
            ApiFixture.Json(new { novaDataFim = Iso(fimInicial.AddMonths(2)), novoValorAluguel = 1100m }));
        Assert.Equal(HttpStatusCode.OK, renovar.StatusCode);
        await AssertStatus(fevId, "cancelada");

        // Termination cancels open charges of the cancelled future installments.
        var marcoId = await Emitir(fev.AddMonths(1));
        var encerrar = await financeiro.PostAsync($"/api/contratos/{contratoId}/encerrar",
            ApiFixture.Json(new { dataEfetiva = Iso(hoje), motivo = "Contrato encerrado em teste" }));
        Assert.Equal(HttpStatusCode.OK, encerrar.StatusCode);
        await AssertStatus(marcoId, "cancelada");
    }

    [Theory]
    [InlineData(true)]  // newer charge B finishes before older charge A
    [InlineData(false)] // older charge A finishes before newer charge B
    public async Task ConcurrentReemission_KeepsNewestChargeEmitidaAndSavesBothPayloads(bool newerFinishesFirst)
    {
        await _api.TokenAdminAsync(); // ensures test DB is migrated and seeded

        using var setupScope = _api.Services.CreateScope();
        var setupDb = setupScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mensalidadeId = await setupDb.Mensalidades.Select(m => m.Id).FirstAsync();
        var userId = await setupDb.Usuarios.Select(u => u.Id).FirstAsync();

        // Simulate two concurrent re-emissions inserting charges A (older) and B (newer)
        // before either finalizes.
        using var scopeA = _api.Services.CreateScope();
        using var scopeB = _api.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<AppDbContext>();

        var chargeA = new Cobranca
        {
            MensalidadeId = mensalidadeId,
            Via = CobrancaVia.Pix,
            Status = CobrancaStatus.Emitida,
            Vencimento = new DateOnly(2027, 6, 10),
            Valor = 1000m,
            Provedor = "Simulado",
            Simulada = true,
            EmitidaPorId = userId,
        };
        dbA.Cobrancas.Add(chargeA);
        await dbA.SaveChangesAsync();

        var chargeB = new Cobranca
        {
            MensalidadeId = mensalidadeId,
            Via = CobrancaVia.Pix,
            Status = CobrancaStatus.Emitida,
            Vencimento = new DateOnly(2027, 6, 10),
            Valor = 1000m,
            Provedor = "Simulado",
            Simulada = true,
            EmitidaPorId = userId,
        };
        dbB.Cobrancas.Add(chargeB);
        await dbB.SaveChangesAsync();

        try
        {
            if (newerFinishesFirst)
            {
                await CobrancaService.FinalizarEmissaoAsync(dbB, mensalidadeId, chargeB, null, "pix-B");
                await CobrancaService.FinalizarEmissaoAsync(dbA, mensalidadeId, chargeA, null, "pix-A");
            }
            else
            {
                await CobrancaService.FinalizarEmissaoAsync(dbA, mensalidadeId, chargeA, null, "pix-A");
                await CobrancaService.FinalizarEmissaoAsync(dbB, mensalidadeId, chargeB, null, "pix-B");
            }

            using var verifyScope = _api.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var persistedA = await verifyDb.Cobrancas.AsNoTracking().SingleAsync(c => c.Id == chargeA.Id);
            var persistedB = await verifyDb.Cobrancas.AsNoTracking().SingleAsync(c => c.Id == chargeB.Id);

            Assert.Equal(CobrancaStatus.Cancelada, persistedA.Status);
            Assert.Equal(CobrancaStatus.Emitida, persistedB.Status);
            Assert.Equal("pix-A", persistedA.PixCopiaECola);
            Assert.Equal("pix-B", persistedB.PixCopiaECola);
        }
        finally
        {
            using var cleanupScope = _api.Services.CreateScope();
            var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await cleanupDb.Cobrancas
                .Where(c => c.Id == chargeA.Id || c.Id == chargeB.Id)
                .ExecuteDeleteAsync();
        }
    }
}
