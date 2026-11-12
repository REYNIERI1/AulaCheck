using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Pruebas.Compartido.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Infraestructura del arreglo del fallo intermitente (docs/qa/fase-4b-resultados.md): tiempos de espera explícitos
/// y diagnóstico cuando un comando agota el tiempo. Solo lectura (WAITFOR y DMV): no escribe en AulaCheckDB.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class DiagnosticoTiempoAgotadoTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void ElContextoDeLasPruebas_UsaElTiempoDeComandoHolgado()
    {
        Assert.Equal(DiagnosticoSql.TiempoComandoSegundos, Db.Database.GetCommandTimeout());
        Assert.Equal(DiagnosticoSql.TiempoConexionSegundos, new SqlConnectionStringBuilder(BaseDePruebas.CadenaConexion).ConnectTimeout);
    }

    [Fact]
    public void ComandoQueAgotaElTiempo_LanzaTimeoutConDiagnostico_YConservaLaSqlException()
    {
        var options = new DbContextOptionsBuilder<AulaCheckDbContext>()
            .UseSqlServer(BaseDePruebas.CadenaConexion, sql => sql.CommandTimeout(1))
            .AddInterceptors(new DiagnosticoTiempoAgotadoInterceptor(BaseDePruebas.CadenaConexion))
            .Options;
        using var db = new AulaCheckDbContext(options);

        var ex = Assert.Throws<TimeoutException>(() => db.Database.ExecuteSqlRaw("WAITFOR DELAY '00:00:03'"));

        Assert.True(DiagnosticoSql.EsTiempoAgotado(ex.InnerException!));
        Assert.Contains("Diagnóstico:", ex.Message, StringComparison.Ordinal);
        Assert.Contains("[memoria-sql]", ex.Message, StringComparison.Ordinal);
        Assert.Contains("[memoria-sistema]", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Capturar_DevuelveMemoriaDeSqlServer_SinLanzar()
    {
        var texto = DiagnosticoSql.Capturar(BaseDePruebas.CadenaConexion);

        Assert.Contains("[memoria-sql] en uso=", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("no disponible", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Capturar_ConUnaCadenaInvalida_NoLanza()
        => Assert.StartsWith("diagnóstico no disponible", DiagnosticoSql.Capturar("Server=.;Database=AulaCheckDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Max Pool Size=0"), StringComparison.Ordinal);
}
