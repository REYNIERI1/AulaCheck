using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using AulaCheck.Pruebas.Compartido.Sql;
using Microsoft.EntityFrameworkCore;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>
/// Acceso a AulaCheckDB para las pruebas. Es la ÚNICA base autorizada: si la cadena apuntara a otra, se aborta.
/// El DbContext se crea SIN siembra de datos demo y SIN estrategia de reintentos (incompatible con transacciones
/// iniciadas por el usuario).
/// </summary>
public static class BaseDePruebas
{
    public const string CadenaConexion =
        "Server=.;Database=AulaCheckDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=60;Application Name=AulaCheck.Tests";

    public const string NombreColeccion = "AulaCheckDB (transacciones con rollback)";

    /// <summary>Las 16 tablas del modelo (13 + TokensRevocados de la Fase 4 + AuditoriaSesiones de la Fase 6 + VinculosParticipante de la Fase 7).</summary>
    public static readonly string[] Tablas =
    [
        "seguridad.Usuarios",
        "academico.Docentes",
        "academico.Estudiantes",
        "academico.Asignaturas",
        "academico.Matriculas",
        "academico.SesionesClase",
        "academico.Participaciones",
        "academico.Asistencias",
        "academico.AjustesAsistencia",
        "integracion.VinculosExternos",
        "integracion.ReunionesVirtuales",
        "integracion.EventosParticipante",
        "integracion.Sincronizaciones",
        "seguridad.TokensRevocados",
        "academico.AuditoriaSesiones",
        "integracion.VinculosParticipante",
    ];

    /// <summary>Aborta si la cadena no apunta exactamente a AulaCheckDB con autenticación de Windows.</summary>
    public static void VerificarDestino()
    {
        var builder = new SqlConnectionStringBuilder(CadenaConexion);
        if (!string.Equals(builder.InitialCatalog, "AulaCheckDB", StringComparison.Ordinal) || !builder.IntegratedSecurity)
        {
            throw new InvalidOperationException("Las pruebas solo pueden usar AulaCheckDB con autenticación de Windows.");
        }
    }

    /// <summary>Crea un DbContext nuevo, sin siembra.</summary>
    public static AulaCheckDbContext CrearContexto()
    {
        VerificarDestino();
        // Tiempo de comando explícito y holgado + diagnóstico si se agota (fallo intermitente de la Fase 4B:
        // SQL Server paginado a disco por presión de memoria respondía con retrasos de hasta ~90 s).
        var options = new DbContextOptionsBuilder<AulaCheckDbContext>()
            .UseSqlServer(CadenaConexion, sql => sql.CommandTimeout(DiagnosticoSql.TiempoComandoSegundos))
            .AddInterceptors(new DiagnosticoTiempoAgotadoInterceptor(CadenaConexion))
            .Options;
        return new AulaCheckDbContext(options);
    }

    /// <summary>Lee (solo lectura) el número de filas de cada tabla, con una conexión independiente.</summary>
    public static IReadOnlyDictionary<string, long> LeerConteos()
    {
        try
        {
            return LeerConteosSinDiagnostico();
        }
        catch (SqlException ex) when (DiagnosticoSql.EsTiempoAgotado(ex))
        {
            throw DiagnosticoSql.ConDiagnostico(ex, CadenaConexion);
        }
    }

    private static Dictionary<string, long> LeerConteosSinDiagnostico()
    {
        VerificarDestino();
        var conteos = new Dictionary<string, long>(StringComparer.Ordinal);
        using var connection = new SqlConnection(CadenaConexion);
        connection.Open();
        using (var dbName = new SqlCommand("SELECT DB_NAME()", connection))
        {
            var nombre = Convert.ToString(dbName.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            if (!string.Equals(nombre, "AulaCheckDB", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Conectado a '{nombre}' en lugar de AulaCheckDB.");
            }
        }

        foreach (var tabla in Tablas)
        {
            // Los nombres provienen de la lista fija de arriba (no de entrada externa).
#pragma warning disable CA2100
            using var command = new SqlCommand($"SELECT COUNT_BIG(*) FROM {tabla}", connection) { CommandTimeout = DiagnosticoSql.TiempoComandoSegundos };
#pragma warning restore CA2100
            conteos[tabla] = Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }

    /// <summary>Describe las diferencias entre dos lecturas de conteos (vacío si son iguales).</summary>
    public static string Diferencias(IReadOnlyDictionary<string, long> antes, IReadOnlyDictionary<string, long> despues)
        => string.Join(
            "; ",
            Tablas.Where(t => antes[t] != despues[t]).Select(t => $"{t}: {antes[t]} -> {despues[t]}"));
}
