using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// 400 de validación de la Fase 4 (parte B) con datos EN MEMORIA: longitudes (medidas ANTES del recorte), email,
/// <c>estado</c> inválido o en minúsculas, PATCH de estado sin cuerpo, paginación y longitud de <c>buscar</c>.
/// Todos son <c>ValidationProblemDetails</c> y no llegan a escribir.
/// </summary>
public sealed class GestionValidacionTests(FakeApiFactory factory) : IClassFixture<FakeApiFactory>
{
    private static readonly string Admin = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);

    private static string S(int n, char c = 'x') => new(c, n);

    private async Task<HttpResponseMessage> Enviar(string metodo, string ruta, string? json = null)
    {
        using var client = factory.CreateClient();
        return await GestionHttp.EnviarAsync(client, metodo, ruta, Admin, json);
    }

    private static string Asignatura(string? codigo = "QA-V", string? nombre = "[QA] V", string? seccion = "QA", string? periodo = "2026-III", int? docenteId = GestionAcademicaFalsa.DocentePropioId)
        => GestionHttp.Json(new { codigo, nombre, seccion, periodo, docenteId });

    private static string Estudiante(string? numeroCuenta = "QA-V", string? nombreCompleto = "[QA] V", string? emailInstitucional = "v@qa.aulacheck.test")
        => GestionHttp.Json(new { numeroCuenta, nombreCompleto, emailInstitucional });

    public static TheoryData<string, string> AsignaturasInvalidas() => new()
    {
        { Asignatura(codigo: S(21)), "Codigo" },
        { Asignatura(codigo: "  " + S(19) + "  "), "Codigo" },   // 23 antes del recorte, 19 después: el contrato mide antes
        { Asignatura(nombre: S(151)), "Nombre" },
        { Asignatura(seccion: S(11)), "Seccion" },
        { Asignatura(periodo: S(21)), "Periodo" },
        { Asignatura(codigo: null), "Codigo" },
        { Asignatura(nombre: null), "Nombre" },
        { Asignatura(seccion: ""), "Seccion" },
        { Asignatura(periodo: null), "Periodo" },
        { Asignatura(docenteId: null), "DocenteId" },
        { Asignatura(docenteId: 0), "DocenteId" },
        { Asignatura(docenteId: -1), "DocenteId" },
        { "{}", "Codigo" },
        { """{"codigo":"QA","nombre":"N","seccion":"QA","periodo":"P","docenteId":"abc"}""", "docenteId" },
        { "{ no es json", "$" },
    };

    [Theory]
    [MemberData(nameof(AsignaturasInvalidas))]
    public async Task PostYPutAsignatura_Invalida_400(string json, string clave)
    {
        var antes = factory.Academico.Guardados;

        using var post = await Enviar("POST", "/api/asignaturas", json);
        using var put = await Enviar("PUT", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}", json);

        await GestionHttp.AssertValidacionAsync(post, clave);
        await GestionHttp.AssertValidacionAsync(put, clave);
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Fact]
    public async Task Asignatura_LimitesExactos_201()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..10];
        using var r = await Enviar("POST", "/api/asignaturas", Asignatura(codigo: "QA-" + sufijo + "1234567", nombre: S(150), seccion: S(10), periodo: S(20)));

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }

    public static TheoryData<string, string> EstudiantesInvalidos() => new()
    {
        { Estudiante(numeroCuenta: S(21)), "NumeroCuenta" },
        { Estudiante(numeroCuenta: " " + S(20)), "NumeroCuenta" },   // 21 antes del recorte
        { Estudiante(nombreCompleto: S(151)), "NombreCompleto" },
        { Estudiante(emailInstitucional: S(250) + "@qa.test"), "EmailInstitucional" },   // 258
        { Estudiante(emailInstitucional: "no-es-correo"), "EmailInstitucional" },
        { Estudiante(emailInstitucional: ""), "EmailInstitucional" },
        { Estudiante(emailInstitucional: null), "EmailInstitucional" },
        { Estudiante(numeroCuenta: null), "NumeroCuenta" },
        { Estudiante(nombreCompleto: "   "), "NombreCompleto" },
        { "{}", "NumeroCuenta" },
    };

    [Theory]
    [MemberData(nameof(EstudiantesInvalidos))]
    public async Task PostYPutEstudiante_Invalido_400(string json, string clave)
    {
        var antes = factory.Academico.Guardados;

        using var post = await Enviar("POST", "/api/estudiantes", json);
        using var put = await Enviar("PUT", $"/api/estudiantes/{GestionAcademicaFalsa.EstudianteLibreId}", json);

        await GestionHttp.AssertValidacionAsync(post, clave);
        await GestionHttp.AssertValidacionAsync(put, clave);
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Theory]
    [InlineData("/api/asignaturas/{a}/estado", "{}", "Activa")]
    [InlineData("/api/asignaturas/{a}/estado", """{"activa":null}""", "Activa")]
    [InlineData("/api/asignaturas/{a}/estado", """{"activa":"si"}""", "activa")]
    [InlineData("/api/estudiantes/{e}/estado", "{}", "Activo")]
    [InlineData("/api/estudiantes/{e}/estado", """{"activo":null}""", "Activo")]
    [InlineData("/api/estudiantes/{e}/estado", """{"activa":false}""", "Activo")]   // propiedad equivocada
    public async Task PatchDeEstado_SinValor_400(string plantilla, string json, string clave)
    {
        var antes = factory.Academico.Guardados;

        using var r = await Enviar("PATCH", Ruta(plantilla), json);

        await GestionHttp.AssertValidacionAsync(r, clave);
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Theory]
    [InlineData("/api/asignaturas/{a}/estado")]
    [InlineData("/api/estudiantes/{e}/estado")]
    [InlineData("/api/asignaturas/{a}/matriculas/{m}")]
    public async Task PatchDeEstado_SinCuerpo_NoEscribe(string plantilla)
    {
        // Sin cuerpo ni Content-Type: ASP.NET Core responde 415 (Unsupported Media Type) antes de validar. Con un
        // Content-Type JSON y cuerpo vacío responde 400. En ambos casos no hay escritura.
        var antes = factory.Academico.Guardados;
        using var client = factory.CreateClient();

        using var sinNada = await GestionHttp.EnviarAsync(client, "PATCH", Ruta(plantilla), Admin);
        using var vacio = await GestionHttp.EnviarAsync(client, "PATCH", Ruta(plantilla), Admin, string.Empty);

        Assert.True(sinNada.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnsupportedMediaType, $"Sin cuerpo: {(int)sinNada.StatusCode}");
        Assert.Equal(HttpStatusCode.BadRequest, vacio.StatusCode);
        Assert.Equal("application/problem+json", vacio.Content.Headers.ContentType?.MediaType);
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Theory]
    [InlineData("activa")]
    [InlineData("ACTIVA")]
    [InlineData("retirada")]
    [InlineData("Inactiva")]
    [InlineData("")]
    [InlineData(" Activa")]
    [InlineData("Activa ")]
    [InlineData("1")]
    [InlineData("Activa\n")]
    public async Task PatchMatricula_EstadoInvalido_400(string estado)
    {
        var antes = factory.Academico.Guardados;

        using var r = await Enviar("PATCH", Ruta("/api/asignaturas/{a}/matriculas/{m}"), GestionHttp.Json(new { estado }));

        await GestionHttp.AssertValidacionAsync(r, "Estado");
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"estado":null}""")]
    [InlineData("""{"estado":1}""")]
    public async Task PatchMatricula_SinEstado_400(string json)
    {
        using var r = await Enviar("PATCH", Ruta("/api/asignaturas/{a}/matriculas/{m}"), json);

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData("activa")]
    [InlineData("RETIRADA")]
    [InlineData("Otro")]
    [InlineData("1")]
    public async Task ListarMatriculas_EstadoInvalido_400(string estado)
    {
        using var r = await Enviar("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas?estado={estado}");

        await GestionHttp.AssertValidacionAsync(r, "estado");
    }

    [Theory]
    [InlineData("Activa")]
    [InlineData("Retirada")]
    public async Task ListarMatriculas_EstadoValido_200(string estado)
    {
        using var r = await Enviar("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas?estado={estado}");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.All((await Http.JsonAsync(r)).EnumerateArray(), m => Assert.Equal(estado, m.GetProperty("estado").GetString()));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"estudianteId":0}""")]
    [InlineData("""{"estudianteId":-4}""")]
    [InlineData("""{"estudianteId":null}""")]
    public async Task PostMatricula_SinEstudiante_400(string json)
    {
        var antes = factory.Academico.Guardados;

        using var r = await Enviar("POST", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", json);

        await GestionHttp.AssertValidacionAsync(r, "EstudianteId");
        Assert.Equal(antes, factory.Academico.Guardados);
    }

    [Theory]
    [InlineData("/api/asignaturas", "tamano=0", "tamano")]
    [InlineData("/api/asignaturas", "tamano=101", "tamano")]
    [InlineData("/api/asignaturas", "tamano=-1", "tamano")]
    [InlineData("/api/asignaturas", "pagina=0", "pagina")]
    [InlineData("/api/asignaturas", "pagina=-1", "pagina")]
    [InlineData("/api/asignaturas", "pagina=abc", "pagina")]
    [InlineData("/api/asignaturas", "activa=quiza", "activa")]
    [InlineData("/api/asignaturas", "periodo=123456789012345678901", "periodo")]
    [InlineData("/api/estudiantes", "tamano=0", "tamano")]
    [InlineData("/api/estudiantes", "tamano=101", "tamano")]
    [InlineData("/api/estudiantes", "pagina=0", "pagina")]
    [InlineData("/api/estudiantes", "activo=2", "activo")]
    public async Task Listados_ParametrosInvalidos_400(string ruta, string consulta, string clave)
    {
        using var r = await Enviar("GET", ruta + "?" + consulta);

        await GestionHttp.AssertValidacionAsync(r, clave);
    }

    [Theory]
    [InlineData("/api/asignaturas")]
    [InlineData("/api/estudiantes")]
    public async Task Listados_BuscarDe101_400_Y100_200(string ruta)
    {
        using var largo = await Enviar("GET", $"{ruta}?buscar={S(101, 'b')}");
        using var limite = await Enviar("GET", $"{ruta}?buscar={S(100, 'b')}");

        await GestionHttp.AssertValidacionAsync(largo, "buscar");
        Assert.Equal(HttpStatusCode.OK, limite.StatusCode);
    }

    [Theory]
    [InlineData("/api/asignaturas", "tamano=1")]
    [InlineData("/api/asignaturas", "tamano=100")]
    [InlineData("/api/asignaturas", "pagina=2147483647&tamano=100")]
    [InlineData("/api/estudiantes", "tamano=1")]
    [InlineData("/api/estudiantes", "tamano=100")]
    [InlineData("/api/estudiantes", "pagina=2147483647&tamano=100")]
    public async Task Listados_LimitesValidos_200(string ruta, string consulta)
    {
        using var r = await Enviar("GET", ruta + "?" + consulta);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Validacion_MensajesEnEspanol()
    {
        using var r = await Enviar("POST", "/api/estudiantes", Estudiante(numeroCuenta: S(21), emailInstitucional: "no-es-correo"));

        var errores = (await Http.JsonAsync(r)).GetProperty("errors");
        var mensajes = errores.EnumerateObject().SelectMany(p => p.Value.EnumerateArray().Select(m => m.GetString()!)).ToList();
        Assert.Contains("El número de cuenta no puede superar 20 caracteres.", mensajes);
        Assert.Contains("El correo institucional no tiene un formato válido.", mensajes);
    }

    private static string Ruta(string plantilla)
        => plantilla.Replace("{a}", GestionAcademicaFalsa.AsignaturaPropiaId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{e}", GestionAcademicaFalsa.EstudianteLibreId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{m}", GestionAcademicaFalsa.EstudianteMatriculadoId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
}
