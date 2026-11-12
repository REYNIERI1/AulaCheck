namespace AulaCheck.Integrations.Canvas;

/// <summary>
/// Resuelve la carpeta de datos del simulador de Canvas y la subcarpeta de un periodo, sin salir de ella.
/// </summary>
internal static class CanvasDataPathResolver
{
    /// <summary>Máximo de carpetas superiores que se revisan desde la raíz del contenido.</summary>
    private const int MaxNivelesSuperiores = 8;

    /// <summary>
    /// Devuelve la ruta absoluta de la carpeta de datos, o <c>null</c> si no existe.
    /// <list type="bullet">
    /// <item>Ruta absoluta: se usa tal cual.</item>
    /// <item>Ruta relativa: se prueba primero contra <paramref name="contentRootPath"/> y luego contra sus carpetas
    /// superiores, hasta la raíz del repositorio (la primera carpeta que contiene <c>.git</c>). Así funciona igual
    /// desde <c>backend/src/AulaCheck.Api</c> (API) que desde la carpeta de salida de las pruebas, y nunca se busca
    /// fuera del repositorio.</item>
    /// </list>
    /// </summary>
    public static string? ResolverRaiz(string? rutaDatos, string contentRootPath)
    {
        if (string.IsNullOrWhiteSpace(rutaDatos) || string.IsNullOrWhiteSpace(contentRootPath))
        {
            return null;
        }

        try
        {
            if (Path.IsPathRooted(rutaDatos))
            {
                var absoluta = Path.GetFullPath(rutaDatos);
                return Directory.Exists(absoluta) ? absoluta : null;
            }

            var carpeta = new DirectoryInfo(Path.GetFullPath(contentRootPath));
            for (var nivel = 0; carpeta is not null && nivel <= MaxNivelesSuperiores; nivel++)
            {
                var candidata = Path.GetFullPath(Path.Combine(carpeta.FullName, rutaDatos));
                if (Directory.Exists(candidata))
                {
                    return candidata;
                }

                // Raíz del repositorio: no se sube más.
                var git = Path.Combine(carpeta.FullName, ".git");
                if (Directory.Exists(git) || File.Exists(git))
                {
                    break;
                }

                carpeta = carpeta.Parent;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// Indica si el periodo solo contiene caracteres permitidos (<c>[A-Za-z0-9-]</c>, hasta 20). Impide la navegación
    /// de rutas (<c>..</c>, separadores, unidades, caracteres especiales).
    /// </summary>
    public static bool PeriodoValido(string? periodo)
    {
        if (string.IsNullOrEmpty(periodo) || periodo.Length > 20)
        {
            return false;
        }

        foreach (var c in periodo)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Devuelve la carpeta del periodo dentro de <paramref name="raiz"/>, o <c>null</c> si el periodo no es válido o
    /// si la ruta resultante quedara fuera de la raíz (defensa en profundidad).
    /// </summary>
    public static string? CarpetaPeriodo(string raiz, string periodo)
    {
        if (!PeriodoValido(periodo))
        {
            return null;
        }

        var raizNormalizada = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raiz)) + Path.DirectorySeparatorChar;
        var carpeta = Path.GetFullPath(Path.Combine(raizNormalizada, periodo));
        var dentro = carpeta.StartsWith(raizNormalizada, StringComparison.OrdinalIgnoreCase)
            && carpeta.Length > raizNormalizada.Length;
        return dentro ? carpeta : null;
    }
}
