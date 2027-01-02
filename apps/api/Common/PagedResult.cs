namespace ImobiManager.Api.Common;

/// <summary>Resultado paginado padrão das listagens.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Pagina, int TamanhoPagina, int Total);

public static class Paging
{
    public const int TamanhoMaxPagina = 100;
    public const int TamanhoPadrao = 20;
    public const int PaginaMax = int.MaxValue / TamanhoMaxPagina;

    public static (int Pagina, int Tamanho) Normalizar(int? pagina, int? tamanho)
    {
        var tam = tamanho is > 0 and <= TamanhoMaxPagina ? tamanho.Value : TamanhoPadrao;
        var pag = pagina is > 0 ? Math.Min(pagina.Value, PaginaMax) : 1;
        return (pag, tam);
    }
}
