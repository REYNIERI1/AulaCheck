namespace AulaCheck.Application.Common;

/// <summary>Límites de los listados paginados (contrato de la Fase 4, parte B).</summary>
public static class Paginacion
{
    /// <summary>Tamaño de página por defecto.</summary>
    public const int TamanoPorDefecto = 20;

    /// <summary>Tamaño de página máximo.</summary>
    public const int TamanoMaximo = 100;

    /// <summary>Longitud máxima del texto de búsqueda.</summary>
    public const int BuscarMaxLength = 100;

    /// <summary>
    /// Recorta el texto de búsqueda; devuelve <c>null</c> si queda vacío (sin filtro).
    /// </summary>
    public static string? NormalizarBusqueda(string? buscar)
        => string.IsNullOrWhiteSpace(buscar) ? null : buscar.Trim();
}

/// <summary>Página de resultados.</summary>
/// <param name="Items">Elementos de la página.</param>
/// <param name="Total">Total de elementos que cumplen el filtro (en todas las páginas).</param>
/// <param name="NumeroPagina">Número de página (desde 1).</param>
/// <param name="Tamano">Tamaño de página solicitado.</param>
public sealed record Pagina<T>(IReadOnlyList<T> Items, int Total, int NumeroPagina, int Tamano)
{
    /// <summary>Página vacía.</summary>
    public static Pagina<T> Vacia(int numeroPagina, int tamano) => new([], 0, numeroPagina, tamano);
}

/// <summary>Valor vacío para los casos de uso que no devuelven datos (p. ej. un DELETE).</summary>
public sealed record Vacio
{
    private Vacio()
    {
    }

    /// <summary>Única instancia.</summary>
    public static Vacio Valor { get; } = new();
}
