namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>
/// Fixture de la colección: toma los conteos de las 13 tablas ANTES de la primera prueba y los vuelve a leer
/// DESPUÉS de la última. Si difieren, la limpieza de la colección falla (y con ella la ejecución).
/// </summary>
public sealed class AislamientoFixture : IDisposable
{
    public AislamientoFixture()
    {
        ConteosIniciales = BaseDePruebas.LeerConteos();
    }

    /// <summary>Conteos leídos antes de ejecutar cualquier prueba de la colección.</summary>
    public IReadOnlyDictionary<string, long> ConteosIniciales { get; }

    public void Dispose()
    {
        var finales = BaseDePruebas.LeerConteos();
        var diferencias = BaseDePruebas.Diferencias(ConteosIniciales, finales);
        if (diferencias.Length > 0)
        {
            throw new InvalidOperationException(
                $"AulaCheckDB cambió tras la colección de pruebas: {diferencias}");
        }
    }
}

/// <summary>Todas las pruebas de base de datos se ejecutan en esta colección, de forma secuencial.</summary>
[CollectionDefinition(BaseDePruebas.NombreColeccion)]
public sealed class ColeccionAulaCheckDb : ICollectionFixture<AislamientoFixture>
{
}
