namespace AulaCheck.Pruebas.Compartido;

/// <summary>
/// Carpetas temporales de las pruebas, SIEMPRE dentro de <c>C:\Proyectos\AulaCheck\.tools</c> (ignorada por Git): nunca
/// en el directorio temporal del sistema. Cada carpeta se llama <c>qa-canvas-&lt;guid&gt;</c> y la borra quien la crea.
/// </summary>
public static class CarpetaTemporalQa
{
    /// <summary>Raíz del repositorio (la primera carpeta superior que contiene <c>.git</c>).</summary>
    public static string RaizRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".git")) && !File.Exists(Path.Combine(dir.FullName, ".git")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio desde la carpeta de las pruebas.");
    }

    /// <summary>Crea y devuelve una carpeta nueva <c>.tools/qa-canvas-&lt;guid&gt;</c>.</summary>
    public static string Crear()
    {
        var raiz = Path.Combine(RaizRepositorio(), ".tools", "qa-canvas-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);
        return raiz;
    }

    /// <summary>Borra una carpeta creada con <see cref="Crear"/> (solo si está dentro de <c>.tools</c> y se llama <c>qa-canvas-*</c>).</summary>
    public static void Borrar(string carpeta)
    {
        var tools = Path.Combine(RaizRepositorio(), ".tools") + Path.DirectorySeparatorChar;
        var completa = Path.GetFullPath(carpeta);
        if (!completa.StartsWith(tools, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(completa).StartsWith("qa-canvas-", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Solo se borran carpetas temporales qa-canvas-* de .tools.");
        }

        if (Directory.Exists(completa))
        {
            Directory.Delete(completa, recursive: true);
        }
    }
}
