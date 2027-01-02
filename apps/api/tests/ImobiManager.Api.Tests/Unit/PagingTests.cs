using ImobiManager.Api.Common;

namespace ImobiManager.Api.Tests.Unit;

public class PagingTests
{
    [Theory]
    [InlineData(null, null, 1, 20)]
    [InlineData(0, 0, 1, 20)]
    [InlineData(-5, 200, 1, 20)]
    [InlineData(int.MaxValue, 100, Paging.PaginaMax, 100)]
    [InlineData(100_000_000, 100, Paging.PaginaMax, 100)]
    public void Normalizar_ClampsPageToPreventOffsetOverflow(int? pagina, int? tamanho, int expectedPag, int expectedTam)
    {
        var (pag, tam) = Paging.Normalizar(pagina, tamanho);

        Assert.Equal(expectedPag, pag);
        Assert.Equal(expectedTam, tam);
        Assert.True((pag - 1) * tam >= 0);
    }
}
