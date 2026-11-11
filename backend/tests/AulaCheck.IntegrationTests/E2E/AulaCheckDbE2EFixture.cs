using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// API en Development contra la AulaCheckDB REAL, con una clave JWT de PRUEBA. No migra ni siembra
/// (Database:SeedDemoData=false) y nunca envía contraseñas incorrectas a los usuarios demo.
/// </summary>
public sealed class E2EApiFactory : ApiFactoryBase
{
    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["ConnectionStrings:AulaCheckDb"] = AulaCheckDbE2EFixture.CadenaConexion;
        config["Database:SeedDemoData"] = "false";
        return config;
    }
}

/// <summary>
/// Fixture de la colección E2E:
/// - adquiere el bloqueo entre procesos compartido con AulaCheck.DatabaseTests;
/// - lee los conteos de las 13 tablas al empezar y exige que sean iguales al terminar;
/// - crea usuarios TEMPORALES propios (<c>qa-&lt;guid&gt;@qa.aulacheck.test</c>, nombre <c>[QA] ...</c>) y los BORRA siempre,
///   incluso si la prueba falla (cada prueba usa try/finally y, además, el fixture borra cualquier resto al final).
/// </summary>
public sealed class AulaCheckDbE2EFixture : IAsyncLifetime
{
    public const string CadenaConexion =
        "Server=.;Database=AulaCheckDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Application Name=AulaCheck.IntegrationTests";

    public const string DominioQa = "@qa.aulacheck.test";
    public const string PrefijoQa = "[QA] ";

    public static readonly string[] Tablas =
    [
        "seguridad.Usuarios", "academico.Docentes", "academico.Estudiantes", "academico.Asignaturas",
        "academico.Matriculas", "academico.SesionesClase", "academico.Participaciones", "academico.Asistencias",
        "academico.AjustesAsistencia", "integracion.VinculosExternos", "integracion.ReunionesVirtuales",
        "integracion.EventosParticipante", "integracion.Sincronizaciones",
    ];

    private FileStream? _bloqueo;

    public E2EApiFactory Factory { get; } = new();

    public IReadOnlyDictionary<string, long> ConteosIniciales { get; private set; } = new Dictionary<string, long>();

    public async Task InitializeAsync()
    {
        VerificarDestino();
        _bloqueo = BloqueoAulaCheckDb.Adquirir(TimeSpan.FromMinutes(10));
        await BorrarRestosQaAsync(); // por si una ejecución anterior se interrumpió
        ConteosIniciales = await LeerConteosAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            await Factory.DisposeAsync();
            await BorrarRestosQaAsync();
            var finales = await LeerConteosAsync();
            var diferencias = Tablas.Where(t => ConteosIniciales[t] != finales[t]).Select(t => $"{t}: {ConteosIniciales[t]} -> {finales[t]}").ToList();
            if (diferencias.Count > 0)
            {
                throw new InvalidOperationException("AulaCheckDB cambió tras las pruebas E2E: " + string.Join("; ", diferencias));
            }
        }
        finally
        {
            _bloqueo?.Dispose();
        }
    }

    public static AulaCheckDbContext CrearContexto()
    {
        VerificarDestino();
        return new AulaCheckDbContext(new DbContextOptionsBuilder<AulaCheckDbContext>().UseSqlServer(CadenaConexion).Options);
    }

    /// <summary>Crea (y confirma) un usuario temporal [QA] con una contraseña aleatoria propia.</summary>
    public static async Task<(int Id, string Email, string Password)> CrearUsuarioTemporalAsync(RolUsuario rol, bool activo = true)
    {
        var password = "Qa.E2E-" + Guid.NewGuid().ToString("N")[..12] + "!";
        var email = $"qa-{Guid.NewGuid():N}{DominioQa}";
        var usuario = new Usuario(email, new PasswordHasherService().Hash(password), PrefijoQa + "Temporal E2E", rol, DateTime.UtcNow);
        if (!activo)
        {
            usuario.Desactivar();
        }

        await using var db = CrearContexto();
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        return (usuario.Id, email, password);
    }

    /// <summary>Borra un usuario temporal (solo si es [QA] con el dominio de QA).</summary>
    public static async Task BorrarUsuarioTemporalAsync(int id)
    {
        await using var db = CrearContexto();
        var candidato = await db.Usuarios.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.Email, u.NombreCompleto }).SingleOrDefaultAsync();
        if (candidato is null)
        {
            return;
        }

        if (!candidato.Email.EndsWith(DominioQa, StringComparison.Ordinal) || !candidato.NombreCompleto.StartsWith(PrefijoQa, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Se intentó borrar un usuario que no es temporal de QA (Id {id}).");
        }

        await db.Usuarios.Where(u => u.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>Borra cualquier usuario temporal [QA] que haya quedado (identificado por dominio Y prefijo).</summary>
    public static async Task<int> BorrarRestosQaAsync()
    {
        await using var db = CrearContexto();
        var candidatos = await db.Usuarios.AsNoTracking()
            .Where(u => u.Email.EndsWith(DominioQa))
            .Select(u => new { u.Id, u.NombreCompleto })
            .ToListAsync();
        var ids = candidatos.Where(c => c.NombreCompleto.StartsWith(PrefijoQa, StringComparison.Ordinal)).Select(c => c.Id).ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        return await db.Usuarios.Where(u => ids.Contains(u.Id)).ExecuteDeleteAsync();
    }

    public static async Task<Dictionary<string, long>> LeerConteosAsync()
    {
        var conteos = new Dictionary<string, long>(StringComparer.Ordinal);
        await using var connection = new SqlConnection(CadenaConexion);
        await connection.OpenAsync();
        foreach (var tabla in Tablas)
        {
#pragma warning disable CA2100 // Los nombres provienen de la lista fija de arriba.
            await using var command = new SqlCommand($"SELECT COUNT_BIG(*) FROM {tabla}", connection);
#pragma warning restore CA2100
            conteos[tabla] = Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }

    /// <summary>Ejecuta una consulta de solo lectura y devuelve las filas como diccionarios.</summary>
    public static async Task<List<Dictionary<string, object?>>> ConsultarAsync(string sql, params (string Nombre, object Valor)[] parametros)
    {
        var filas = new List<Dictionary<string, object?>>();
        await using var connection = new SqlConnection(CadenaConexion);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Las consultas son constantes de las pruebas; los valores van como parámetros.
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        foreach (var (nombre, valor) in parametros)
        {
            command.Parameters.AddWithValue(nombre, valor);
        }

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var fila = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                fila[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            filas.Add(fila);
        }

        return filas;
    }

    private static void VerificarDestino()
    {
        var builder = new SqlConnectionStringBuilder(CadenaConexion);
        if (!string.Equals(builder.InitialCatalog, "AulaCheckDB", StringComparison.Ordinal) || !builder.IntegratedSecurity)
        {
            throw new InvalidOperationException("Las pruebas E2E solo pueden usar AulaCheckDB con autenticación de Windows.");
        }
    }
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionE2E : ICollectionFixture<AulaCheckDbE2EFixture>
{
    public const string Nombre = "AulaCheckDB E2E (usuarios temporales con limpieza)";
}
