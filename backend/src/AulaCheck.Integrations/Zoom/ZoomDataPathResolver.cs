using AulaCheck.Integrations.Canvas;

namespace AulaCheck.Integrations.Zoom;

/// <summary>
/// Resuelve la carpeta de escenarios del simulador de Zoom y el archivo de un escenario, sin salir de ella.
/// La raíz se resuelve con la misma lógica que el simulador de Canvas (<see cref="CanvasDataPathResolver.ResolverRaiz"/>).
/// </summary>
internal static class ZoomDataPathResolver
{
    /// <summary>Subcarpeta de <c>RutaDatos</c> que contiene los escenarios.</summary>
    public const string CarpetaEscenarios = "escenarios";

    /// <summary>Extensión de los archivos de escenario.</summary>
    public const string Extension = ".json";

    /// <summary>Longitud máxima del nombre de un escenario.</summary>
    public const int LongitudMaximaNombre = 50;

    /// <summary>
    /// Devuelve la ruta absoluta de la carpeta de escenarios (<c>&lt;RutaDatos&gt;/escenarios</c>), o <c>null</c> si
    /// no existe.
    /// </summary>
    public static string? ResolverCarpetaEscenarios(string? rutaDatos, string contentRootPath)
    {
        var raiz = CanvasDataPathResolver.ResolverRaiz(rutaDatos, contentRootPath);
        if (raiz is null)
        {
            return null;
        }

        var carpeta = Path.Combine(raiz, CarpetaEscenarios);
        return Directory.Exists(carpeta) ? carpeta : null;
    }

    /// <summary>
    /// Indica si el nombre solo contiene <c>[a-z0-9-]</c>, con 1 a 50 caracteres. Impide la navegación de rutas
    /// (<c>..</c>, separadores, unidades, mayúsculas que en Windows coincidirían con otro archivo, caracteres especiales).
    /// </summary>
    public static bool NombreValido(string? nombre)
    {
        if (string.IsNullOrEmpty(nombre) || nombre.Length > LongitudMaximaNombre)
        {
            return false;
        }

        foreach (var c in nombre)
        {
            if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Devuelve la ruta del archivo del escenario dentro de <paramref name="carpetaEscenarios"/>, o <c>null</c> si el
    /// nombre no es válido o si la ruta resultante quedara fuera de la carpeta (defensa en profundidad).
    /// </summary>
    public static string? ArchivoEscenario(string carpetaEscenarios, string nombre)
    {
        if (!NombreValido(nombre))
        {
            return null;
        }

        var raizNormalizada = Path.TrimEndingDirectorySeparator(Path.GetFullPath(carpetaEscenarios)) + Path.DirectorySeparatorChar;
        var archivo = Path.GetFullPath(Path.Combine(raizNormalizada, nombre + Extension));
        var dentro = archivo.StartsWith(raizNormalizada, StringComparison.OrdinalIgnoreCase)
            && archivo.Length > raizNormalizada.Length
            && string.Equals(Path.GetDirectoryName(archivo) + Path.DirectorySeparatorChar, raizNormalizada, StringComparison.OrdinalIgnoreCase);
        return dentro ? archivo : null;
    }
}
