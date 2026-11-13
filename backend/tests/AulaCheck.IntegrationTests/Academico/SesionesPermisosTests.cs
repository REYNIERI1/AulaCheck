using System.Net;
using System.Reflection;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>Proxy que falla ante CUALQUIER llamada: demuestra que una respuesta se decidió sin tocar la base.</summary>
public class SinBase : DispatchProxy
{
    public static T Crear<T>()
        where T : class
        => DispatchProxy.Create<T, SinBase>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        => throw new InvalidOperationException("QA: acceso a la base no esperado (" + targetMethod?.Name + ").");
}

/// <summary>
/// API con datos falsos (Fases 3 y 4) y SIN base para las sesiones: los repositorios de la Fase 6 y la ejecución
/// serializada son proxies que fallan si se usan.
/// </summary>
public sealed class SesionesSinBaseApiFactory : FakeApiFactory
{
    protected override void ConfigurarServicios(IServiceCollection services)
    {
        base.ConfigurarServicios(services);
        services.RemoveAll<ISesionesClaseRepository>();
        services.RemoveAll<IAuditoriaSesionesRepository>();
        services.RemoveAll<IEjecucionSerializada>();
        services.AddScoped(_ => SinBase.Crear<ISesionesClaseRepository>());
        services.AddScoped(_ => SinBase.Crear<IAuditoriaSesionesRepository>());
        services.AddScoped(_ => SinBase.Crear<IEjecucionSerializada>());

        // Fase 7: la ingesta de Zoom tampoco toca la base.
        services.RemoveAll<IIngestaZoomRepository>();
        services.AddScoped(_ => SinBase.Crear<IIngestaZoomRepository>());

        // Fase 8: la asistencia tampoco toca la base.
        services.RemoveAll<IAsistenciasRepository>();
        services.AddScoped(_ => SinBase.Crear<IAsistenciasRepository>());

        // Fase 9: los reportes tampoco tocan la base.
        services.RemoveAll<IReportesRepository>();
        services.AddScoped(_ => SinBase.Crear<IReportesRepository>());
    }
}

/// <summary>API con datos falsos y configuración adicional (p. ej. la sección <c>Sesiones</c>).</summary>
public sealed class SesionesConfigApiFactory(Dictionary<string, string?> extra) : FakeApiFactory
{
    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        foreach (var (clave, valor) in extra)
        {
            config[clave] = valor;
        }

        return config;
    }
}

/// <summary>
/// Fase 6: matriz completa de permisos (401 y 403, contrato "Matriz de permisos (Fase 6)") y validaciones 400 que se
/// deciden ANTES de buscar la sesión o la asignatura (orden 401/403 → 400 → 404), sin acceso a la base. Los casos
/// positivos y los 404 por acceso ajeno se prueban contra la base real en <c>SesionesClaseE2ETests</c>.
/// </summary>
public sealed class SesionesPermisosTests(SesionesSinBaseApiFactory factory) : IClassFixture<SesionesSinBaseApiFactory>
{
    private const string Inicio = "2031-03-03T14:00:00Z";
    private const string Fin = "2031-03-03T15:00:00Z";
    private const string CuerpoSesion = "{\"titulo\":\"[QA] Permisos\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"" + Fin + "\"}";
    private const string CuerpoRecurrencia = "{\"titulo\":\"[QA] Serie\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}";
    private const string CuerpoParametros = "{\"toleranciaMinutosPredeterminada\":5,\"porcentajeMinimoPredeterminado\":80}";

    /// <summary>Endpoints de la Fase 6 y el código esperado para anónimo, Estudiante, Docente y Administrador (0 = no aplica sin base).</summary>
    public static TheoryData<string, string, string?, string, int> Matriz()
    {
        var datos = new TheoryData<string, string, string?, string, int>();
        void Fila(string metodo, string ruta, string? cuerpo, int estudiante, int docente)
        {
            datos.Add(metodo, ruta, cuerpo, "Anonimo", 401);
            if (estudiante != 0)
            {
                datos.Add(metodo, ruta, cuerpo, "Estudiante", estudiante);
            }

            if (docente != 0)
            {
                datos.Add(metodo, ruta, cuerpo, "Docente", docente);
            }
        }

        // Lectura: Estudiante y Docente pasan la autorización por rol (su alcance se prueba contra la base).
        Fila("GET", "/api/sesiones", null, 0, 0);
        Fila("GET", "/api/sesiones/1", null, 0, 0);

        // Escrituras: Estudiante → 403.
        Fila("POST", "/api/asignaturas/1/sesiones", CuerpoSesion, 403, 0);
        Fila("POST", "/api/asignaturas/1/sesiones/recurrentes", CuerpoRecurrencia, 403, 0);
        Fila("PUT", "/api/sesiones/1", CuerpoSesion, 403, 0);
        Fila("POST", "/api/sesiones/1/iniciar", null, 403, 0);
        Fila("POST", "/api/sesiones/1/finalizar", null, 403, 0);
        Fila("POST", "/api/sesiones/1/cancelar", null, 403, 0);
        Fila("POST", "/api/sesiones/1/cancelar", "{\"motivo\":\"x\"}", 403, 0);

        // Auditoría y parámetros.
        Fila("GET", "/api/sesiones/1/auditoria", null, 403, 0);
        Fila("GET", "/api/auditoria/sesiones", null, 403, 403);
        Fila("GET", "/api/asignaturas/1/parametros-asistencia", null, 403, 0);
        Fila("PUT", "/api/asignaturas/1/parametros-asistencia", CuerpoParametros, 403, 403);
        return datos;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisosFase6_401y403(string metodo, string ruta, string? cuerpo, string rol, int esperado)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, GestionHttp.Token(rol), cuerpo);

        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(r);
        }
        else
        {
            await Http.AssertProblemAsync(r, (HttpStatusCode)esperado, Http.DetalleProhibido);
        }
    }

    [Theory]
    [InlineData("Docente")]
    [InlineData("Estudiante")]
    [InlineData("Administrador")]
    public async Task Anonimo_YTokenInvalido_401_EnTodas(string rolDeReferencia)
    {
        using var client = factory.CreateClient();
        foreach (var ruta in new[] { "/api/sesiones", "/api/sesiones/1", "/api/sesiones/1/auditoria", "/api/auditoria/sesiones", "/api/asignaturas/1/parametros-asistencia" })
        {
            using var r = await Http.GetConAuthorizationAsync(client, ruta, "Bearer " + GestionHttp.Token(rolDeReferencia) + "x");
            await Http.AssertNoAutenticadoAsync(r);
        }
    }

    // ---------- 400 antes que 404 (sin tocar la base) ----------

    public static TheoryData<string, string, string> Invalidos() => new()
    {
        // Sesión: fechas sin zona, duración, título, parámetros.
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"2031-03-03T14:00:00\",\"finProgramadoUtc\":\"" + Fin + "\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"2031-03-03T15:00:00\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"2031-03-03T14:14:59Z\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"2031-03-03T22:00:01Z\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"" + Inicio + "\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"   \",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"" + Fin + "\"}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"" + Fin + "\",\"porcentajeMinimo\":75.555}" },
        { "POST", "/api/asignaturas/1/sesiones", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"" + Fin + "\",\"toleranciaMinutos\":61}" },
        { "PUT", "/api/sesiones/1", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"" + Inicio + "\",\"finProgramadoUtc\":\"2031-03-03T14:10:00Z\"}" },
        { "PUT", "/api/sesiones/1", "{\"titulo\":\"[QA]\",\"inicioProgramadoUtc\":\"2031-03-03T14:00:00\",\"finProgramadoUtc\":\"" + Fin + "\"}" },

        // Recurrencia: días, rango, hora, duración, formato de fechas.
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"Lunes\",\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-09-03\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-04\",\"diasSemana\":[\"Domingo\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"24:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-03\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":481}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"03/03/2031\",\"fechaFin\":\"2031-03-17\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },
        { "POST", "/api/asignaturas/1/sesiones/recurrentes", "{\"titulo\":\"[QA]\",\"fechaInicio\":\"2031-03-17\",\"fechaFin\":\"2031-03-03\",\"diasSemana\":[\"Lunes\"],\"horaInicio\":\"19:00\",\"duracionMinutos\":60}" },

        // Cancelar, parámetros y consultas.
        { "POST", "/api/sesiones/1/cancelar", "{\"motivo\":\"" + new string('m', 501) + "\"}" },
        { "PUT", "/api/asignaturas/1/parametros-asistencia", "{\"toleranciaMinutosPredeterminada\":61,\"porcentajeMinimoPredeterminado\":80}" },
        { "PUT", "/api/asignaturas/1/parametros-asistencia", "{\"toleranciaMinutosPredeterminada\":5,\"porcentajeMinimoPredeterminado\":80.555}" },
        { "PUT", "/api/asignaturas/1/parametros-asistencia", "{\"toleranciaMinutosPredeterminada\":5}" },
        { "GET", "/api/sesiones?desde=2031-03-03T00:00:00", string.Empty },
        { "GET", "/api/sesiones?hasta=2031-03-03", string.Empty },
        { "GET", "/api/sesiones?estado=Activa", string.Empty },
        { "GET", "/api/auditoria/sesiones?hasta=2031-03-03T00:00:00", string.Empty },
        { "GET", "/api/auditoria/sesiones?accion=Borrada", string.Empty },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Validacion_400_AntesDeTocarLaBase(string metodo, string ruta, string cuerpo)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, GestionHttp.Token("Administrador"), cuerpo.Length == 0 ? null : cuerpo);
        var root = await Http.AssertProblemAsync(r, HttpStatusCode.BadRequest, null);
        Assert.True(root.TryGetProperty("errors", out var errores) && errores.EnumerateObject().Any(), root.ToString());
    }

    [Fact]
    public async Task CancelarSinContentTypeConCuerpo_415_SinTocarLaBase()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/sesiones/1/cancelar")
        {
            Content = new ByteArrayContent("{\"motivo\":\"x\"}"u8.ToArray()),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GestionHttp.Token("Administrador"));
        using var r = await client.SendAsync(request);
        await Http.AssertProblemAsync(r, HttpStatusCode.UnsupportedMediaType, null);
    }

    /// <summary>La configuración <c>Sesiones</c> se valida al arrancar: una zona o una anticipación inválidas impiden iniciar la API.</summary>
    [Theory]
    [InlineData("Zona/Inexistente", "60")]
    [InlineData("", "60")]
    [InlineData("America/Tegucigalpa", "-1")]
    [InlineData("America/Tegucigalpa", "1441")]
    public void ConfiguracionDeSesionesInvalida_LaApiNoArranca(string zona, string anticipacion)
    {
        using var f = new SesionesConfigApiFactory(new() { ["Sesiones:ZonaHoraria"] = zona, ["Sesiones:MinutosAnticipacionInicio"] = anticipacion });
        var ex = Assert.ThrowsAny<Exception>(() => f.CreateClient());
        Assert.Contains("Sesiones:", ex.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("America/Tegucigalpa", "60")]
    [InlineData("Central America Standard Time", "0")]
    [InlineData("America/New_York", "1440")]
    public async Task ConfiguracionDeSesionesValida_LaApiArranca(string zona, string anticipacion)
    {
        await using var f = new SesionesConfigApiFactory(new() { ["Sesiones:ZonaHoraria"] = zona, ["Sesiones:MinutosAnticipacionInicio"] = anticipacion });
        using var client = f.CreateClient();
        using var r = await client.GetAsync(new Uri("/health", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task SinBase_ElProxyFallaSiSeUsa_ControlDeLaPrueba()
    {
        // Control: con un cuerpo válido la petición SÍ llega a la base (proxy) y falla con 500. Así, los 400/401/403
        // anteriores demuestran que se decidieron antes de acceder a los datos.
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/sesiones/1/iniciar", GestionHttp.Token("Administrador"));
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.DoesNotContain("QA: acceso a la base", await r.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
