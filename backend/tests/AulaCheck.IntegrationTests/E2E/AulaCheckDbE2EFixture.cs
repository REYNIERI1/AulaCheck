using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Infrastructure.Security;
using AulaCheck.Pruebas.Compartido.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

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
/// Igual que <see cref="E2EApiFactory"/>, pero con TODOS los logs habilitados (Trace) y solo el proveedor de captura:
/// sirve para analizar qué registra EF Core en las carreras (Fase 4, parte B).
/// </summary>
public sealed class E2ETraceApiFactory : ApiFactoryBase
{
    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["ConnectionStrings:AulaCheckDb"] = AulaCheckDbE2EFixture.CadenaConexion;
        config["Database:SeedDemoData"] = "false";
        config["Logging:LogLevel:Default"] = "Trace";
        config["Logging:LogLevel:Microsoft"] = "Trace";
        config["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace";
        config["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Trace";
        return config;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(Logs);
            logging.SetMinimumLevel(LogLevel.Trace);
        });
    }
}

/// <summary>
/// Fixture de la colección E2E:
/// - adquiere el bloqueo entre procesos compartido con AulaCheck.DatabaseTests;
/// - lee los conteos de las 16 tablas (13 + TokensRevocados de la Fase 4 + AuditoriaSesiones de la Fase 6 + VinculosParticipante de la Fase 7) al empezar y exige que sean iguales al terminar;
/// - crea usuarios TEMPORALES propios (<c>qa-&lt;guid&gt;@qa.aulacheck.test</c>, nombre <c>[QA] ...</c>) y los BORRA siempre,
///   incluso si la prueba falla (cada prueba usa try/finally y, además, el fixture borra cualquier resto al final).
/// </summary>
public sealed class AulaCheckDbE2EFixture : IAsyncLifetime
{
    public const string CadenaConexion =
        "Server=.;Database=AulaCheckDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=60;Application Name=AulaCheck.IntegrationTests";

    public const string DominioQa = "@qa.aulacheck.test";
    public const string PrefijoQa = "[QA] ";

    public static readonly string[] Tablas =
    [
        "seguridad.Usuarios", "academico.Docentes", "academico.Estudiantes", "academico.Asignaturas",
        "academico.Matriculas", "academico.SesionesClase", "academico.Participaciones", "academico.Asistencias",
        "academico.AjustesAsistencia", "integracion.VinculosExternos", "integracion.ReunionesVirtuales",
        "integracion.EventosParticipante", "integracion.Sincronizaciones", "seguridad.TokensRevocados", "academico.AuditoriaSesiones", "integracion.VinculosParticipante",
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
        SesionesNoQaIniciales = await LeerSesionesNoQaAsync();
        HuellaAcademicaNoQaInicial = await LeerHuellaAcademicaNoQaAsync();
    }

    /// <summary>
    /// Fase 4 (parte B): filas y checksum de los datos académicos que NO son temporales [QA] (docentes, asignaturas,
    /// estudiantes y matrículas demo). Al terminar debe ser idéntica: las pruebas nunca modifican datos demo.
    /// </summary>
    public IReadOnlyList<string> HuellaAcademicaNoQaInicial { get; private set; } = [];

    /// <summary>
    /// Fase 4: "Id|Activo|SelloSeguridad" de los usuarios que NO son temporales [QA] (los demo). Al terminar debe ser
    /// idéntico: las pruebas nunca rotan el sello ni desactivan a un usuario demo.
    /// </summary>
    public IReadOnlyList<string> SesionesNoQaIniciales { get; private set; } = [];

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

            if (!SesionesNoQaIniciales.SequenceEqual(await LeerSesionesNoQaAsync(), StringComparer.Ordinal))
            {
                throw new InvalidOperationException("Las pruebas E2E cambiaron el sello de seguridad o el estado Activo de un usuario demo.");
            }

            if (!HuellaAcademicaNoQaInicial.SequenceEqual(await LeerHuellaAcademicaNoQaAsync(), StringComparer.Ordinal))
            {
                throw new InvalidOperationException("Las pruebas E2E cambiaron datos académicos demo (asignaturas, estudiantes, matrículas o docentes).");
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
        return new AulaCheckDbContext(new DbContextOptionsBuilder<AulaCheckDbContext>().UseSqlServer(CadenaConexion, sql => sql.CommandTimeout(DiagnosticoSql.TiempoComandoSegundos)).AddInterceptors(new DiagnosticoTiempoAgotadoInterceptor(CadenaConexion)).Options);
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

        // Fase 4 (parte B): una ficha [QA] puede estar vinculada al usuario (FK NO ACTION): primero los datos académicos [QA].
        await BorrarAcademicosQaAsync();

        // Fase 4: la FK de TokensRevocados es NO ACTION; primero se borran los tokens revocados del usuario temporal.
        // Fase 6: la auditoría de sesiones que registró el usuario temporal (FK NO ACTION).
        await db.VinculosParticipante.Where(v => v.UsuarioId == id).ExecuteDeleteAsync(); // Fase 7
        await db.AuditoriaSesiones.Where(a => a.UsuarioId == id).ExecuteDeleteAsync();
        await db.TokensRevocados.Where(t => t.UsuarioId == id).ExecuteDeleteAsync();
        await db.Usuarios.Where(u => u.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>Patrón de los datos académicos temporales: asignaturas <c>QA-…</c> de la sección <c>QA</c>.</summary>
    public const string FiltroAsignaturasQa = "Codigo LIKE N'QA-%' AND Seccion = N'QA'";

    /// <summary>Patrón de las fichas temporales: número <c>QA-…</c>, nombre <c>[QA] …</c> y correo del dominio de QA.</summary>
    public const string FiltroEstudiantesQa = "NumeroCuenta LIKE N'QA-%' AND NombreCompleto LIKE N'[[]QA] %' AND EmailInstitucional LIKE N'%@qa.aulacheck.test'";

    /// <summary>
    /// Fase 4 (parte B): borra TODOS los datos académicos temporales [QA], en el orden que exigen las FK NO ACTION:
    /// matrículas → asignaturas → fichas de estudiantes. Una sola transacción. Nunca toca filas que no cumplan los
    /// patrones de QA (<see cref="FiltroAsignaturasQa"/>, <see cref="FiltroEstudiantesQa"/>).
    /// </summary>
    /// <returns>Filas borradas (matrículas + asignaturas + estudiantes).</returns>
    public static async Task<int> BorrarAcademicosQaAsync()
    {
        VerificarDestino();
        await using var connection = new SqlConnection(CadenaConexion);
        await connection.OpenAsync();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync();
#pragma warning disable CA2100 // Sentencia constante de las pruebas (filtros fijos de QA).
        await using var command = new SqlCommand(
            $"""
            SET XACT_ABORT ON;
            SET QUOTED_IDENTIFIER ON;
            SET ANSI_NULLS ON;
            DECLARE @a TABLE (Id int PRIMARY KEY);
            DECLARE @e TABLE (Id int PRIMARY KEY);
            INSERT INTO @a SELECT Id FROM academico.Asignaturas WHERE {FiltroAsignaturasQa};
            INSERT INTO @e SELECT Id FROM academico.Estudiantes WHERE {FiltroEstudiantesQa};
            -- Fase 7 y 6: datos de Zoom y auditoría de las sesiones de las asignaturas [QA], y los que referencian a
            -- fichas [QA], en el orden de las FK NO ACTION: VinculosParticipante → EventosParticipante →
            -- ReunionesVirtuales → Participaciones → AuditoriaSesiones → SesionesClase (QUOTED_IDENTIFIER ON).
            DECLARE @s TABLE (Id int PRIMARY KEY);
            INSERT INTO @s SELECT Id FROM academico.SesionesClase WHERE AsignaturaId IN (SELECT Id FROM @a);
            -- Fase 8: asistencia (AjustesAsistencia → Asistencias) de las sesiones [QA] y de las fichas [QA].
            DELETE FROM academico.AjustesAsistencia WHERE AsistenciaId IN (SELECT Id FROM academico.Asistencias WHERE SesionClaseId IN (SELECT Id FROM @s) OR EstudianteId IN (SELECT Id FROM @e));
            DELETE FROM academico.Asistencias WHERE SesionClaseId IN (SELECT Id FROM @s) OR EstudianteId IN (SELECT Id FROM @e);
            DELETE FROM integracion.VinculosParticipante WHERE ReunionVirtualId IN (SELECT r.Id FROM integracion.ReunionesVirtuales r WHERE r.SesionClaseId IN (SELECT Id FROM @s)) OR EstudianteId IN (SELECT Id FROM @e);
            DELETE FROM integracion.EventosParticipante WHERE ReunionVirtualId IN (SELECT r.Id FROM integracion.ReunionesVirtuales r WHERE r.SesionClaseId IN (SELECT Id FROM @s));
            DELETE FROM integracion.ReunionesVirtuales WHERE SesionClaseId IN (SELECT Id FROM @s);
            DELETE FROM academico.Participaciones WHERE SesionClaseId IN (SELECT Id FROM @s);
            DELETE FROM academico.AuditoriaSesiones WHERE SesionClaseId IN (SELECT Id FROM @s);
            DELETE FROM academico.SesionesClase WHERE Id IN (SELECT Id FROM @s);
            DELETE FROM academico.Matriculas WHERE AsignaturaId IN (SELECT Id FROM @a) OR EstudianteId IN (SELECT Id FROM @e);
            DECLARE @m int = @@ROWCOUNT;
            DELETE FROM academico.Asignaturas WHERE Id IN (SELECT Id FROM @a);
            DECLARE @as int = @@ROWCOUNT;
            DELETE FROM academico.Estudiantes WHERE Id IN (SELECT Id FROM @e);
            SELECT @m + @as + @@ROWCOUNT;
            """,
            connection,
            tx);
#pragma warning restore CA2100
        var filas = Convert.ToInt32(await EjecutarAsync(command, c => c.ExecuteScalarAsync()), System.Globalization.CultureInfo.InvariantCulture);
        await tx.CommitAsync();
        return filas;
    }

    /// <summary>
    /// "tabla|filas|checksum" de los datos académicos que NO son [QA] (solo lectura). Las matrículas de una
    /// asignatura o ficha [QA] cuentan como [QA].
    /// </summary>
    public static async Task<List<string>> LeerHuellaAcademicaNoQaAsync()
    {
        var filas = await ConsultarAsync(
            $"""
            SELECT 'Docentes' AS t, COUNT(*) AS n, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS h FROM academico.Docentes
            UNION ALL SELECT 'Asignaturas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asignaturas WHERE NOT ({FiltroAsignaturasQa})
            UNION ALL SELECT 'Estudiantes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Estudiantes WHERE NOT ({FiltroEstudiantesQa})
            UNION ALL SELECT 'Matriculas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Matriculas m
                WHERE m.AsignaturaId NOT IN (SELECT Id FROM academico.Asignaturas WHERE {FiltroAsignaturasQa})
                  AND m.EstudianteId NOT IN (SELECT Id FROM academico.Estudiantes WHERE {FiltroEstudiantesQa})
            UNION ALL SELECT 'UsuariosNoQa', COUNT(*), CHECKSUM_AGG(CHECKSUM(Id, Email, PasswordHash, NombreCompleto, Rol, Activo, SelloSeguridad)) FROM seguridad.Usuarios
                WHERE NOT (Email LIKE N'%@qa.aulacheck.test' AND NombreCompleto LIKE N'[[]QA] %')
            """);
        return filas.Select(f => $"{f["t"]}|{f["n"]}|{f["h"]}").ToList();
    }

    /// <summary>
    /// Vincula una ficha [QA] con un usuario temporal [QA] (no hay endpoint para hacerlo). Falla si alguno de los dos
    /// no es [QA] o si no afecta exactamente a una fila.
    /// </summary>
    public static async Task VincularUsuarioQaAsync(int estudianteId, int usuarioId)
    {
        VerificarDestino();
        await using var connection = new SqlConnection(CadenaConexion);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Sentencia constante; los valores van como parámetros.
        await using var command = new SqlCommand(
            $"""
            UPDATE academico.Estudiantes SET UsuarioId = @u
            WHERE Id = @e AND {FiltroEstudiantesQa}
              AND EXISTS (SELECT 1 FROM seguridad.Usuarios WHERE Id = @u AND Email LIKE N'%@qa.aulacheck.test' AND NombreCompleto LIKE N'[[]QA] %')
            """,
            connection);
#pragma warning restore CA2100
        command.Parameters.AddWithValue("@e", estudianteId);
        command.Parameters.AddWithValue("@u", usuarioId);
        if (await EjecutarAsync(command, c => c.ExecuteNonQueryAsync()) != 1)
        {
            throw new InvalidOperationException($"No se pudo vincular la ficha {estudianteId} con el usuario {usuarioId}: ¿no son [QA]?");
        }
    }

    /// <summary>
    /// Borra cualquier resto temporal [QA]: primero los datos académicos (matrículas → asignaturas → fichas), después
    /// los TokensRevocados de los usuarios [QA] y por último los usuarios (identificados por dominio Y prefijo).
    /// </summary>
    /// <returns>Usuarios borrados.</returns>
    public static async Task<int> BorrarRestosQaAsync()
    {
        await BorrarAcademicosQaAsync();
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

        await db.VinculosParticipante.Where(v => ids.Contains(v.UsuarioId)).ExecuteDeleteAsync(); // Fase 7, FK NO ACTION
        await db.AuditoriaSesiones.Where(a => ids.Contains(a.UsuarioId)).ExecuteDeleteAsync(); // Fase 6, FK NO ACTION
        await db.TokensRevocados.Where(t => ids.Contains(t.UsuarioId)).ExecuteDeleteAsync(); // FK NO ACTION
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
            conteos[tabla] = Convert.ToInt64(await EjecutarAsync(command, c => c.ExecuteScalarAsync()), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }

    /// <summary>"Id|Activo|SelloSeguridad" de los usuarios que no son temporales [QA], ordenados por Id (solo lectura).</summary>
    public static async Task<List<string>> LeerSesionesNoQaAsync()
    {
        var filas = await ConsultarAsync(
            "SELECT Id, Activo, SelloSeguridad FROM seguridad.Usuarios WHERE NOT (Email LIKE @d AND NombreCompleto LIKE @p) ORDER BY Id",
            ("@d", "%" + DominioQa),
            ("@p", "[[]QA] %"));
        return filas.Select(f => $"{f["Id"]}|{f["Activo"]}|{f["SelloSeguridad"]}").ToList();
    }

    /// <summary>
    /// Cambia <c>Activo</c> por SQL (como lo haría un administrador en la base), SOLO en un usuario temporal [QA]:
    /// la sentencia exige el dominio y el prefijo de QA y falla si no afecta exactamente a una fila.
    /// </summary>
    public static Task CambiarActivoQaAsync(int id, bool activo)
        => EjecutarSobreUsuarioQaAsync(
            "UPDATE seguridad.Usuarios SET Activo = @activo WHERE Id = @id AND Email LIKE @d AND NombreCompleto LIKE @p",
            id,
            ("@activo", activo));

    /// <summary>Inserta una fila en TokensRevocados (dato del usuario temporal [QA]; falla si el usuario no es [QA]).</summary>
    public static Task InsertarTokenRevocadoQaAsync(int id, string jti, DateTime expiraEnUtc)
        => EjecutarSobreUsuarioQaAsync(
            """
            INSERT INTO seguridad.TokensRevocados (Jti, UsuarioId, ExpiraEnUtc, RevocadoEnUtc)
            SELECT @jti, u.Id, @exp, SYSUTCDATETIME() FROM seguridad.Usuarios u
            WHERE u.Id = @id AND u.Email LIKE @d AND u.NombreCompleto LIKE @p
            """,
            id,
            ("@jti", jti),
            ("@exp", expiraEnUtc));

    private static async Task EjecutarSobreUsuarioQaAsync(string sql, int id, params (string Nombre, object Valor)[] parametros)
    {
        VerificarDestino();
        await using var connection = new SqlConnection(CadenaConexion);
        await connection.OpenAsync();
#pragma warning disable CA2100 // Sentencias constantes de las pruebas; los valores van como parámetros.
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@d", "%" + DominioQa);
        command.Parameters.AddWithValue("@p", "[[]QA] %");
        foreach (var (nombre, valor) in parametros)
        {
            command.Parameters.AddWithValue(nombre, valor);
        }

        var filas = await EjecutarAsync(command, c => c.ExecuteNonQueryAsync());
        if (filas != 1)
        {
            throw new InvalidOperationException($"La sentencia sobre el usuario temporal {id} afectó {filas} filas (se esperaba 1): ¿no es un usuario [QA]?");
        }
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

        await using var reader = await EjecutarAsync(command, c => c.ExecuteReaderAsync());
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

    /// <summary>
    /// Ejecuta un comando de las pruebas con un tiempo de espera explícito y holgado. Si aun así se agota, el error
    /// incluye el diagnóstico de bloqueos y memoria de SQL Server (fallo intermitente, docs/qa/fase-4b-resultados.md).
    /// </summary>
    private static async Task<T> EjecutarAsync<T>(SqlCommand command, Func<SqlCommand, Task<T>> ejecutar)
    {
        command.CommandTimeout = DiagnosticoSql.TiempoComandoSegundos;
        try
        {
            return await ejecutar(command);
        }
        catch (SqlException ex) when (DiagnosticoSql.EsTiempoAgotado(ex))
        {
            throw DiagnosticoSql.ConDiagnostico(ex, CadenaConexion);
        }
    }

    /// <summary>
    /// Borra varios usuarios temporales intentando TODOS aunque alguno falle (así un fallo no deja restos que hagan
    /// fallar en cascada a las pruebas siguientes). Si hubo errores, al final intenta la limpieza general
    /// (<see cref="BorrarRestosQaAsync"/>) y relanza los errores juntos.
    /// </summary>
    public static async Task BorrarUsuariosTemporalesAsync(params int[] ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var errores = new List<Exception>();
        foreach (var id in ids)
        {
            try
            {
                await BorrarUsuarioTemporalAsync(id);
            }
            catch (Exception ex) when (ex is SqlException or TimeoutException or InvalidOperationException or DbUpdateException)
            {
                errores.Add(ex);
            }
        }

        if (errores.Count == 0)
        {
            return;
        }

        try
        {
            await BorrarRestosQaAsync();
        }
        catch (Exception ex) when (ex is SqlException or TimeoutException or InvalidOperationException or DbUpdateException)
        {
            errores.Add(ex);
        }

        throw new AggregateException("Falló la limpieza de usuarios temporales [QA].", errores);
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
