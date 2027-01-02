using ImobiManager.Api.Domain;
using ImobiManager.Api.Feeds;

namespace ImobiManager.Api.Tests.Unit;

public class VrsyncXmlTests
{
    [Theory]
    [InlineData(FinalidadeImovel.Locacao, "locação")]
    [InlineData(FinalidadeImovel.Venda, "venda")]
    [InlineData(FinalidadeImovel.Ambas, "locação ou venda")]
    public void AnuncioTexto_UsesFinalidadeInFallback(FinalidadeImovel finalidade, string expected)
    {
        var imovel = new Imovel
        {
            Finalidade = finalidade,
            Bairro = "Centro",
            Cidade = "Curitiba",
            Uf = "PR",
        };

        var texto = VrsyncXml.AnuncioTexto(imovel);

        Assert.Equal($"Imóvel para {expected} em Centro, Curitiba/PR.", texto);
    }

    [Fact]
    public void AnuncioTexto_PrefersAnuncioDescricaoOverDescricao()
    {
        var imovel = new Imovel
        {
            Finalidade = FinalidadeImovel.Venda,
            AnuncioDescricao = "  Anúncio customizado  ",
            Descricao = "Descrição interna",
            Bairro = "Centro",
            Cidade = "Curitiba",
            Uf = "PR",
        };

        Assert.Equal("Anúncio customizado", VrsyncXml.AnuncioTexto(imovel));
    }
}
