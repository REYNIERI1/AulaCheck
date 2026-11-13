using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Reloj controlable SOLO para <see cref="SesionesClaseService"/> (Fase 6): sin fijar, devuelve la hora real. El
/// resto de la API (emisión y validación de JWT, sellos, logs) sigue usando el reloj del sistema.
/// </summary>
public sealed class RelojFalso : TimeProvider
{
    private readonly Lock _cerrojo = new();
    private DateTimeOffset? _fijo;

    /// <summary>Fija la hora que verá el servicio de sesiones.</summary>
    public void Fijar(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("La hora del reloj falso debe ser UTC.", nameof(utc));
        }

        lock (_cerrojo)
        {
            _fijo = new DateTimeOffset(utc);
        }
    }

    /// <summary>Vuelve a la hora real.</summary>
    public void Real()
    {
        lock (_cerrojo)
        {
            _fijo = null;
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_cerrojo)
        {
            return _fijo ?? TimeProvider.System.GetUtcNow();
        }
    }
}

/// <summary>
/// API contra la AulaCheckDB REAL (sin siembra) con el reloj falso en el servicio de sesiones y, opcionalmente,
/// interceptores de EF Core y configuración adicional.
/// </summary>
public sealed class SesionesE2EFactory(RelojFalso reloj, IInterceptor[]? interceptores = null, Dictionary<string, string?>? extra = null) : ApiFactoryBase
{
    public RelojFalso Reloj { get; } = reloj;

    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["ConnectionStrings:AulaCheckDb"] = AulaCheckDbE2EFixture.CadenaConexion;
        config["Database:SeedDemoData"] = "false";
        foreach (var (clave, valor) in extra ?? [])
        {
            config[clave] = valor;
        }

        return config;
    }

    protected override void ConfigurarServicios(IServiceCollection services)
    {
        services.RemoveAll<SesionesClaseService>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<SesionesClaseService>(sp, (TimeProvider)Reloj));

        // Fase 7: la ingesta de Zoom usa el mismo reloj (ventana de eventos, margen de tardíos y fechas de proceso).
        services.RemoveAll<AulaCheck.Application.Zoom.IngestaZoomService>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<AulaCheck.Application.Zoom.IngestaZoomService>(sp, (TimeProvider)Reloj));

        // Fase 8: el motor de asistencia también (margen de eventos tardíos y CalculadoEnUtc).
        services.RemoveAll<AulaCheck.Application.Asistencia.AsistenciaService>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<AulaCheck.Application.Asistencia.AsistenciaService>(sp, (TimeProvider)Reloj));
        if (interceptores is { Length: > 0 })
        {
            services.ConfigureDbContext<AulaCheckDbContext>(o => o.AddInterceptors(interceptores));
        }
    }
}

/// <summary>Fixture de clase: una API con reloj falso compartida por las pruebas de una clase (se ejecutan en serie).</summary>
public sealed class SesionesE2EContexto : IAsyncLifetime
{
    public RelojFalso Reloj { get; } = new();

    public SesionesE2EFactory Factory { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new SesionesE2EFactory(Reloj);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>Respuesta HTTP ya leída.</summary>
public sealed record Respuesta(HttpStatusCode Codigo, JsonElement Json, string Texto, Uri? Location, string? TipoContenido)
{
    public string? CodigoError => Json.ValueKind == JsonValueKind.Object && Json.TryGetProperty("codigo", out var c) ? c.GetString() : null;

    public string? EstadoActual => Json.ValueKind == JsonValueKind.Object && Json.TryGetProperty("estadoActual", out var e) ? e.GetString() : null;

    public string? Detalle => Json.ValueKind == JsonValueKind.Object && Json.TryGetProperty("detail", out var d) ? d.GetString() : null;

    public int Id => Json.GetProperty("id").GetInt32();

    public override string ToString() => $"{(int)Codigo} {Texto}";
}

/// <summary>
/// Línea base DINÁMICA de las E2E de la Fase 6: Id máximos de SesionesClase y AuditoriaSesiones, filas de la auditoría
/// y huella COMPLETA (todas las columnas, incluidas las de la Fase 6) de las sesiones y asignaturas existentes. La
/// limpieza solo borra lo que tenga un Id mayor (lo creado por la prueba).
/// </summary>
public sealed record LineaBaseSesiones(int MaxSesion, long MaxAuditoria, int FilasAuditoria, IReadOnlyList<string> Huella);

/// <summary>Utilidades de las E2E de la Fase 6.</summary>
public static class SesionesE2E
{
    public const string Docente01 = "docente01@demo.aulacheck.test";
    public const string Docente02 = "docente02@demo.aulacheck.test";
    public const string CodigoDemoIs1 = "DEMO-IS1";

    /// <summary>Máximo de sesiones que una prueba puede crear (protección de la limpieza).</summary>
    public const int MaximoSesiones = 1000;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Lunes entre 2030 y ~2045. Fase 8 (fallo intermitente): antes era un sorteo independiente en cada llamada, y dos
    /// llamadas de una misma prueba podían caer en la misma semana: las sesiones del mismo docente (todas a las 14:00)
    /// chocaban con 409 CONFLICTO_HORARIO. Ahora se recorren las 780 semanas con un paso de 41
    /// (coprimo con 780; unos 287 días entre llamadas, más que el mayor desfase que usan las pruebas, 216 días) desde un
    /// inicio aleatorio: no se repiten en el proceso hasta agotar las 780.
    /// </summary>
    public static DateTime SemanaAleatoria()
        => new DateTime(2030, 1, 7, 0, 0, 0, DateTimeKind.Utc).AddDays(7 * (int)((uint)Interlocked.Add(ref _semana, Paso) % Semanas));

    private const int Semanas = 52 * 15;

    private const int Paso = 41;

    private static int _semana = Random.Shared.Next(0, Semanas);

    public static string Iso(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    public static string Sufijo() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    public static object Sesion(DateTime inicio, int minutos = 60, string? titulo = null, int? tolerancia = null, decimal? porcentaje = null)
        => new { titulo = titulo ?? "[QA] Sesión " + Sufijo(), inicioProgramadoUtc = inicio, finProgramadoUtc = inicio.AddMinutes(minutos), toleranciaMinutos = tolerancia, porcentajeMinimo = porcentaje };

    public static object Recurrencia(DateOnly desde, DateOnly hasta, string[] dias, string hora = "19:00", int duracion = 100, int? tolerancia = null, decimal? porcentaje = null, string? titulo = null)
        => new
        {
            titulo = titulo ?? "[QA] Serie " + Sufijo(),
            fechaInicio = desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            fechaFin = hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            diasSemana = dias,
            horaInicio = hora,
            duracionMinutos = duracion,
            toleranciaMinutos = tolerancia,
            porcentajeMinimo = porcentaje,
        };

    /// <summary>Envía una petición. <paramref name="cuerpo"/>: texto JSON literal o un objeto que se serializa (camelCase).</summary>
    public static async Task<Respuesta> PedirAsync(HttpClient client, string metodo, string ruta, string? token, object? cuerpo = null, bool sinContentType = false)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cuerpo is not null)
        {
            var texto = cuerpo as string ?? JsonSerializer.Serialize(cuerpo, Web);
            if (sinContentType)
            {
                request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(texto));
                request.Content.Headers.ContentType = null;
            }
            else
            {
                request.Content = new StringContent(texto, Encoding.UTF8, "application/json");
            }
        }

        using var r = await client.SendAsync(request);
        var cuerpoRespuesta = await r.Content.ReadAsStringAsync();
        JsonElement json = default;
        if (cuerpoRespuesta.Length > 0 && (cuerpoRespuesta[0] == '{' || cuerpoRespuesta[0] == '['))
        {
            using var doc = JsonDocument.Parse(cuerpoRespuesta);
            json = doc.RootElement.Clone();
        }

        // Nunca datos sensibles en las respuestas de la Fase 6.
        Assert.DoesNotContain("passwordHash", cuerpoRespuesta, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selloSeguridad", cuerpoRespuesta, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AQAAAA", cuerpoRespuesta, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", cuerpoRespuesta, StringComparison.Ordinal);
        return new Respuesta(r.StatusCode, json, cuerpoRespuesta, r.Headers.Location, r.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>Exige un código y, si se indica, la extensión <c>codigo</c> y <c>estadoActual</c> del ProblemDetails.</summary>
    public static void Esperar(Respuesta r, HttpStatusCode codigo, string? codigoError = null, string? estadoActual = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        Assert.True(r.Codigo == codigo, $"Esperado {(int)codigo} {codigoError}, obtenido {r}");
        if ((int)codigo >= 400)
        {
            Assert.Equal("application/problem+json", r.TipoContenido);
            Assert.Equal((int)codigo, r.Json.GetProperty("status").GetInt32());
        }

        if (codigoError is not null)
        {
            Assert.Equal(codigoError, r.CodigoError);
        }

        if (estadoActual is not null)
        {
            Assert.Equal(estadoActual, r.EstadoActual);
        }
    }

    public static async Task<int> DocenteIdAsync(string email)
        => (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT d.Id FROM academico.Docentes d JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId WHERE u.Email = @e", ("@e", email)))["Id"]!;

    public static async Task<int> UsuarioIdAsync(string email)
        => (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM seguridad.Usuarios WHERE Email = @e", ("@e", email)))["Id"]!;

    public static async Task<int> ContarAsync(string sql, params (string, object)[] p)
        => Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(sql, p))["n"], CultureInfo.InvariantCulture);

    public static Task<int> ContarSesionesAsync(int asignaturaId)
        => ContarAsync("SELECT COUNT(*) AS n FROM academico.SesionesClase WHERE AsignaturaId = @a", ("@a", asignaturaId));

    public static Task<int> ContarAuditoriaAsync(int sesionId, string? accion = null)
        => accion is null
            ? ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s", ("@s", sesionId))
            : ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s AND Accion = @x", ("@s", sesionId), ("@x", accion));

    /// <summary>Fila de una sesión, directamente de la base.</summary>
    public static async Task<Dictionary<string, object?>> FilaSesionAsync(int id)
        => Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.SesionesClase WHERE Id = @id", ("@id", id)));

    /// <summary>
    /// Cambia el estado de una sesión creada por la prueba (Id mayor que la línea base) por SQL, para la matriz de
    /// transiciones. <c>QUOTED_IDENTIFIER ON</c> por el índice filtrado.
    /// </summary>
    public static async Task ForzarEstadoAsync(LineaBaseSesiones b, int id, EstadoSesion estado, DateTime? inicioReal = null, DateTime? finReal = null)
    {
        ArgumentNullException.ThrowIfNull(b);
        var n = await CanvasE2E.EjecutarAsync(
            """
            SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
            UPDATE academico.SesionesClase SET Estado = @e, InicioRealUtc = @ir, FinRealUtc = @fr WHERE Id = @id AND Id > @max;
            """,
            ("@e", estado.ToString()),
            ("@ir", (object?)inicioReal ?? DBNull.Value),
            ("@fr", (object?)finReal ?? DBNull.Value),
            ("@id", id),
            ("@max", b.MaxSesion));
        Assert.Equal(1, n);
    }

    public static async Task<LineaBaseSesiones> TomarLineaBaseAsync()
    {
        var f = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            """
            SELECT DB_NAME() AS db,
                   (SELECT ISNULL(MAX(Id), 0) FROM academico.SesionesClase) AS s,
                   (SELECT ISNULL(MAX(Id), 0) FROM academico.AuditoriaSesiones) AS a,
                   (SELECT COUNT(*) FROM academico.AuditoriaSesiones) AS filasA,
                   (SELECT COUNT(*) FROM academico.SesionesClase WHERE Titulo LIKE N'[[]QA]%') AS restosQa
            """));
        Assert.Equal("AulaCheckDB", f["db"]);
        Assert.True(Convert.ToInt32(f["restosQa"], CultureInfo.InvariantCulture) == 0, "Hay sesiones [QA] de una ejecución anterior; la prueba no escribe nada.");
        return new LineaBaseSesiones(
            Convert.ToInt32(f["s"], CultureInfo.InvariantCulture),
            Convert.ToInt64(f["a"], CultureInfo.InvariantCulture),
            Convert.ToInt32(f["filasA"], CultureInfo.InvariantCulture),
            await HuellaAsync());
    }

    /// <summary>Huella completa de SesionesClase y Asignaturas (todas las columnas) y de AuditoriaSesiones.</summary>
    public static async Task<List<string>> HuellaAsync()
        => (await AulaCheckDbE2EFixture.ConsultarAsync(
                """
                SELECT 'academico.SesionesClase' AS t, COUNT(*) AS n, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS h FROM academico.SesionesClase
                UNION ALL SELECT 'academico.Asignaturas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asignaturas
                    WHERE NOT (Codigo LIKE N'QA-%' AND Seccion = N'QA')
                UNION ALL SELECT 'academico.AuditoriaSesiones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AuditoriaSesiones
                UNION ALL SELECT 'academico.Participaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Participaciones
                UNION ALL SELECT 'integracion.ReunionesVirtuales', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.ReunionesVirtuales
                UNION ALL SELECT 'integracion.EventosParticipante', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.EventosParticipante
                UNION ALL SELECT 'integracion.VinculosParticipante', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.VinculosParticipante
                UNION ALL SELECT 'academico.Asistencias', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asistencias
                UNION ALL SELECT 'academico.AjustesAsistencia', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AjustesAsistencia
                """))
            .Select(f => $"{f["t"]}|{f["n"]}|{f["h"]}").ToList();

    /// <summary>
    /// Borra lo creado por la prueba en una sola transacción, en el orden de las FK: AuditoriaSesiones → SesionesClase.
    /// Aborta sin borrar nada si hay más sesiones nuevas que <see cref="MaximoSesiones"/>.
    /// </summary>
    public static async Task LimpiarAsync(LineaBaseSesiones b)
    {
        ArgumentNullException.ThrowIfNull(b);
        for (var intento = 1; ; intento++)
        {
            try
            {
                await CanvasE2E.EjecutarAsync(
                    $"""
                    SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
                    BEGIN TRAN;
                    IF (SELECT COUNT(*) FROM academico.SesionesClase WHERE Id > @s) > {MaximoSesiones}
                        THROW 50001, N'Demasiadas sesiones nuevas: la limpieza de QA no borra nada.', 1;
                    -- Fase 8: asistencia de las sesiones nuevas (AjustesAsistencia → Asistencias).
                    DELETE FROM academico.AjustesAsistencia WHERE AsistenciaId IN (SELECT Id FROM academico.Asistencias WHERE SesionClaseId > @s);
                    DELETE FROM academico.Asistencias WHERE SesionClaseId > @s;
                    -- Fase 7: datos de Zoom de las sesiones nuevas (orden de las FK NO ACTION).
                    DELETE FROM integracion.VinculosParticipante WHERE ReunionVirtualId IN (SELECT Id FROM integracion.ReunionesVirtuales WHERE SesionClaseId > @s);
                    DELETE FROM integracion.EventosParticipante WHERE ReunionVirtualId IN (SELECT Id FROM integracion.ReunionesVirtuales WHERE SesionClaseId > @s);
                    DELETE FROM integracion.ReunionesVirtuales WHERE SesionClaseId > @s;
                    DELETE FROM academico.Participaciones WHERE SesionClaseId > @s;
                    DELETE FROM academico.AuditoriaSesiones WHERE Id > @a OR SesionClaseId > @s;
                    DELETE FROM academico.SesionesClase WHERE Id > @s;
                    COMMIT;
                    """,
                    ("@s", b.MaxSesion),
                    ("@a", b.MaxAuditoria));
                return;
            }
            catch (SqlException ex) when (intento < 4 && ex.Number != 50001)
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
            }
        }
    }

    /// <summary>Tras la limpieza: nada por encima de la línea base y huella idéntica.</summary>
    public static async Task VerificarAsync(LineaBaseSesiones b)
    {
        ArgumentNullException.ThrowIfNull(b);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.SesionesClase WHERE Id > @s", ("@s", b.MaxSesion)));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE Id > @a", ("@a", b.MaxAuditoria)));
        Assert.Equal(b.FilasAuditoria, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones"));
        Assert.Equal(b.Huella, await HuellaAsync());
    }
}

/// <summary>
/// Escenario de una E2E de la Fase 6: línea base, Administrador TEMPORAL [QA], tokens de docente01 y docente02 (demo,
/// solo lectura de su cuenta) y utilidades para crear asignaturas [QA] y estudiantes [QA] con su usuario. Al
/// desecharse limpia, en este orden: auditoría y sesiones nuevas → datos académicos [QA] → usuarios temporales, y
/// verifica la línea base.
/// </summary>
public sealed class EscenarioSesiones : IAsyncDisposable
{
    private readonly List<int> _usuarios = [];

    private EscenarioSesiones(HttpClient client, LineaBaseSesiones linea)
    {
        Client = client;
        Base = linea;
    }

    public HttpClient Client { get; }

    public LineaBaseSesiones Base { get; }

    public int AdminId { get; private set; }

    public string Admin { get; private set; } = null!;

    public string Docente01 { get; private set; } = null!;

    public string Docente02 { get; private set; } = null!;

    public int DocenteId01 { get; private set; }

    public int DocenteId02 { get; private set; }

    public int UsuarioDocente01 { get; private set; }

    public static async Task<EscenarioSesiones> CrearAsync(ApiFactoryBase factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var linea = await SesionesE2E.TomarLineaBaseAsync();
        var e = new EscenarioSesiones(factory.CreateClient(), linea);
        try
        {
            var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Administrador);
            e._usuarios.Add(id);
            e.AdminId = id;
            e.Admin = await Http.TokenAsync(e.Client, email, password);
            e.Docente01 = await Http.TokenAsync(e.Client, SesionesE2E.Docente01, DemoDataSeeder.DemoPassword);
            e.Docente02 = await Http.TokenAsync(e.Client, SesionesE2E.Docente02, DemoDataSeeder.DemoPassword);
            e.DocenteId01 = await SesionesE2E.DocenteIdAsync(SesionesE2E.Docente01);
            e.DocenteId02 = await SesionesE2E.DocenteIdAsync(SesionesE2E.Docente02);
            e.UsuarioDocente01 = await SesionesE2E.UsuarioIdAsync(SesionesE2E.Docente01);
            return e;
        }
        catch
        {
            await e.DisposeAsync();
            throw;
        }
    }

    /// <summary>Crea una asignatura [QA] (sección QA) del docente indicado, con el Administrador temporal.</summary>
    public async Task<int> AsignaturaAsync(int docenteId, bool activa = true)
    {
        var codigo = "QA-" + SesionesE2E.Sufijo();
        var r = await SesionesE2E.PedirAsync(Client, "POST", "/api/asignaturas", Admin, new { codigo, nombre = "[QA] Sesiones " + codigo, seccion = "QA", periodo = "2030-I", docenteId });
        SesionesE2E.Esperar(r, HttpStatusCode.Created);
        if (!activa)
        {
            SesionesE2E.Esperar(await SesionesE2E.PedirAsync(Client, "PATCH", $"/api/asignaturas/{r.Id}/estado", Admin, new { activa = false }), HttpStatusCode.OK);
        }

        return r.Id;
    }

    public Task CambiarEstadoAsignaturaAsync(int asignaturaId, bool activa)
        => SesionesE2E.PedirAsync(Client, "PATCH", $"/api/asignaturas/{asignaturaId}/estado", Admin, new { activa });

    /// <summary>
    /// Usuario Estudiante TEMPORAL [QA] con su ficha [QA] vinculada y, si se indica, matriculado (y opcionalmente
    /// retirado) en la asignatura.
    /// </summary>
    public async Task<(int UsuarioId, int EstudianteId, string Token)> EstudianteAsync(int? matricularEn = null, bool retirar = false)
    {
        var (usuarioId, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        _usuarios.Add(usuarioId);
        var cuenta = "QA-" + SesionesE2E.Sufijo();
        var ficha = await SesionesE2E.PedirAsync(Client, "POST", "/api/estudiantes", Admin, new { numeroCuenta = cuenta, nombreCompleto = "[QA] " + cuenta, emailInstitucional = cuenta.ToLowerInvariant() + "@qa.aulacheck.test" });
        SesionesE2E.Esperar(ficha, HttpStatusCode.Created);
        await AulaCheckDbE2EFixture.VincularUsuarioQaAsync(ficha.Id, usuarioId);
        if (matricularEn is { } asignaturaId)
        {
            SesionesE2E.Esperar(await SesionesE2E.PedirAsync(Client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", Admin, new { estudianteId = ficha.Id }), HttpStatusCode.Created);
            if (retirar)
            {
                SesionesE2E.Esperar(await SesionesE2E.PedirAsync(Client, "PATCH", $"/api/asignaturas/{asignaturaId}/matriculas/{ficha.Id}", Admin, new { estado = "Retirada" }), HttpStatusCode.OK);
            }
        }

        return (usuarioId, ficha.Id, await Http.TokenAsync(Client, email, password));
    }

    /// <summary>Usuario temporal [QA] adicional (p. ej. un Docente sin ficha).</summary>
    public async Task<(int Id, string Token)> UsuarioAsync(RolUsuario rol)
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(rol);
        _usuarios.Add(id);
        return (id, await Http.TokenAsync(Client, email, password));
    }

    /// <summary>Crea una sesión y exige 201; devuelve la respuesta.</summary>
    public async Task<Respuesta> CrearSesionAsync(int asignaturaId, DateTime inicio, int minutos = 60, string? token = null, int? tolerancia = null, decimal? porcentaje = null, string? titulo = null)
    {
        var r = await SesionesE2E.PedirAsync(Client, "POST", $"/api/asignaturas/{asignaturaId}/sesiones", token ?? Admin, SesionesE2E.Sesion(inicio, minutos, titulo, tolerancia, porcentaje));
        SesionesE2E.Esperar(r, HttpStatusCode.Created);
        return r;
    }

    public Task<Respuesta> PedirAsync(string metodo, string ruta, string? token, object? cuerpo = null, bool sinContentType = false)
        => SesionesE2E.PedirAsync(Client, metodo, ruta, token, cuerpo, sinContentType);

    public async ValueTask DisposeAsync()
    {
        var errores = new List<Exception>();
        async Task Intentar(Func<Task> paso)
        {
            try
            {
                await paso();
            }
            catch (Exception ex) when (ex is SqlException or TimeoutException or InvalidOperationException or DbUpdateException or AggregateException)
            {
                errores.Add(ex);
            }
        }

        await Intentar(() => SesionesE2E.LimpiarAsync(Base));
        await Intentar(async () => await AulaCheckDbE2EFixture.BorrarAcademicosQaAsync());
        await Intentar(() => AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync([.. _usuarios]));
        Client.Dispose();
        if (errores.Count > 0)
        {
            throw new AggregateException("Falló la limpieza de la E2E de sesiones.", errores);
        }

        await SesionesE2E.VerificarAsync(Base);
        Assert.Equal(0, await SesionesE2E.ContarAsync($"SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE {AulaCheckDbE2EFixture.FiltroAsignaturasQa}"));
    }
}
