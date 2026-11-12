namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>
/// Fixture de la colección: toma los conteos de las 15 tablas ANTES de la primera prueba y los vuelve a leer
/// DESPUÉS de la última. Si difieren, la limpieza de la colección falla (y con ella la ejecución).
/// </summary>
public sealed class AislamientoFixture : IDisposable
{
    // Exclusión mutua con las pruebas E2E de AulaCheck.IntegrationTests (ver BloqueoAulaCheckDb).
    private readonly FileStream _bloqueo;

    public AislamientoFixture()
    {
        _bloqueo = BloqueoAulaCheckDb.Adquirir(TimeSpan.FromMinutes(10));
        try
        {
            ConteosIniciales = BaseDePruebas.LeerConteos();
        }
        catch
        {
            _bloqueo.Dispose();
            throw;
        }
    }

    /// <summary>Conteos leídos antes de ejecutar cualquier prueba de la colección.</summary>
    public IReadOnlyDictionary<string, long> ConteosIniciales { get; }

    public void Dispose()
    {
        try
        {
            var finales = BaseDePruebas.LeerConteos();
            var diferencias = BaseDePruebas.Diferencias(ConteosIniciales, finales);
            if (diferencias.Length > 0)
            {
                throw new InvalidOperationException(
                    $"AulaCheckDB cambió tras la colección de pruebas: {diferencias}");
            }
        }
        finally
        {
            _bloqueo.Dispose();
        }
    }
}

/// <summary>Todas las pruebas de base de datos se ejecutan en esta colección, de forma secuencial.</summary>
[CollectionDefinition(BaseDePruebas.NombreColeccion)]
public sealed class ColeccionAulaCheckDb : ICollectionFixture<AislamientoFixture>
{
}
