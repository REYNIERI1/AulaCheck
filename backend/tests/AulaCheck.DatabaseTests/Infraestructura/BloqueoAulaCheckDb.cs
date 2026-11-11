namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>
/// Bloqueo entre procesos para no ejecutarse a la vez que las pruebas E2E de AulaCheck.IntegrationTests, que
/// confirman (y luego borran) usuarios temporales [QA] en AulaCheckDB: la verificación de conteos de esta colección
/// daría falsos positivos. `dotnet test` sobre la solución ejecuta los proyectos en paralelo.
/// Es un archivo abierto en exclusiva dentro de obj/ (ignorado por Git); se borra al cerrarse y el sistema operativo
/// lo libera si el proceso termina de forma anormal. La MISMA ruta la usa AulaCheck.IntegrationTests (E2E/BloqueoAulaCheckDb.cs).
/// </summary>
internal static class BloqueoAulaCheckDb
{
    public static FileStream Adquirir(TimeSpan espera)
    {
        var ruta = Ruta();
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var limite = DateTime.UtcNow + espera;
        while (true)
        {
            try
            {
                return new FileStream(ruta, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException) when (DateTime.UtcNow < limite)
            {
                Thread.Sleep(250);
            }
            catch (UnauthorizedAccessException) when (DateTime.UtcNow < limite)
            {
                // Windows: el archivo está pendiente de borrado por el otro proceso.
                Thread.Sleep(250);
            }
        }
    }

    private static string Ruta()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AulaCheck.sln")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("No se encontró backend/AulaCheck.sln desde el directorio de las pruebas.");
        }

        return Path.Combine(dir.FullName, "tests", "AulaCheck.DatabaseTests", "obj", "aulacheckdb-pruebas.lock");
    }
}
