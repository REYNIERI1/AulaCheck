using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>Tokens reales (emitidos por la API de pruebas) para cada rol, obtenidos una vez por clase.</summary>
public sealed class SesionesFixture : IAsyncLifetime
{
    public FakeApiFactory Factory { get; } = new();

    public Dictionary<string, string> Tokens { get; } = [];

    public async Task InitializeAsync()
    {
        using var client = Factory.CreateClient();
        Tokens["Administrador"] = await Http.TokenAsync(client, "admin@qa.aulacheck.test", DatosFalsos.Password);
        Tokens["Docente"] = await Http.TokenAsync(client, "docente@qa.aulacheck.test", DatosFalsos.Password);
        Tokens["Estudiante"] = await Http.TokenAsync(client, "estudiante@qa.aulacheck.test", DatosFalsos.Password);
        Tokens["DocenteSinFicha"] = await Http.TokenAsync(client, "docente-sin-ficha@qa.aulacheck.test", DatosFalsos.Password);
        Tokens["EstudianteSinFicha"] = await Http.TokenAsync(client, "estudiante-sin-ficha@qa.aulacheck.test", DatosFalsos.Password);
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>
/// Matriz de permisos completa (docs/contrato-api.md): cada endpoint × {anónimo, Estudiante, Docente, Administrador},
/// formato de 401/403 y respuestas de <c>/api/auth/me</c>.
/// </summary>
public sealed class PermisosTests(SesionesFixture sesiones) : IClassFixture<SesionesFixture>
{
    private HttpClient Cliente() => sesiones.Factory.CreateClient();

    public static TheoryData<string, string, string, int> Matriz()
    {
        var datos = new TheoryData<string, string, string, int>();
        void Fila(string metodo, string ruta, int anonimo, int estudiante, int docente, int admin)
        {
            datos.Add(metodo, ruta, "Anonimo", anonimo);
            datos.Add(metodo, ruta, "Estudiante", estudiante);
            datos.Add(metodo, ruta, "Docente", docente);
            datos.Add(metodo, ruta, "Administrador", admin);
        }

        Fila("GET", "/health", 200, 200, 200, 200);
        Fila("POST", "/api/auth/login", 200, 200, 200, 200);
        Fila("GET", "/api/auth/me", 401, 200, 200, 200);
        Fila("GET", "/api/usuarios", 401, 403, 403, 200);
        Fila("GET", "/api/docentes/me/asignaturas", 401, 403, 200, 403);
        Fila("GET", "/api/estudiantes/me/matriculas", 401, 200, 403, 403);
        return datos;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisos(string metodo, string ruta, string rol, int esperado)
    {
        using var client = Cliente();
        using var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (rol != "Anonimo")
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sesiones.Tokens[rol]);
        }

        if (metodo == "POST")
        {
            request.Content = JsonContent.Create(new { email = "estudiante@qa.aulacheck.test", password = DatosFalsos.Password });
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(esperado, (int)response.StatusCode);
        switch (esperado)
        {
            case 401:
                await Http.AssertNoAutenticadoAsync(response);
                break;
            case 403:
                await Http.AssertProblemAsync(response, HttpStatusCode.Forbidden, Http.DetalleProhibido);
                Assert.Empty(response.Headers.WwwAuthenticate);
                break;
        }
    }

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/usuarios")]
    [InlineData("/api/docentes/me/asignaturas")]
    [InlineData("/api/estudiantes/me/matriculas")]
    public async Task SinToken_401ConWwwAuthenticateBearerYProblemDetails_TambienConAcceptHtml(string ruta)
    {
        using var client = Cliente();
        using var request = new HttpRequestMessage(HttpMethod.Get, ruta);
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await client.SendAsync(request);

        await Http.AssertNoAutenticadoAsync(response);
    }

    [Fact]
    public async Task Me_Docente_ConPerfilDeDocenteYEstudianteNull()
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/auth/me", sesiones.Tokens["Docente"]);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["activo", "docente", "email", "estudiante", "id", "nombreCompleto", "rol", "ultimoAccesoUtc"], Http.Propiedades(json));
        Assert.Equal(DatosFalsos.DocenteId, json.GetProperty("id").GetInt32());
        Assert.Equal("Docente", json.GetProperty("rol").GetString());
        Assert.True(json.GetProperty("activo").GetBoolean());
        Assert.EndsWith("Z", json.GetProperty("ultimoAccesoUtc").GetString(), StringComparison.Ordinal);
        var docente = json.GetProperty("docente");
        Assert.Equal(["codigoEmpleado", "departamento", "id"], Http.Propiedades(docente));
        Assert.Equal(501, docente.GetProperty("id").GetInt32());
        Assert.Equal("QA-D01", docente.GetProperty("codigoEmpleado").GetString());
        Assert.Equal(JsonValueKind.Null, docente.GetProperty("departamento").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("estudiante").ValueKind);
    }

    [Fact]
    public async Task Me_Estudiante_ConFichaYDocenteNull()
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/auth/me", sesiones.Tokens["Estudiante"]);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Estudiante", json.GetProperty("rol").GetString());
        var estudiante = json.GetProperty("estudiante");
        Assert.Equal(["emailInstitucional", "id", "numeroCuenta"], Http.Propiedades(estudiante));
        Assert.Equal(701, estudiante.GetProperty("id").GetInt32());
        Assert.Equal("QA-0001", estudiante.GetProperty("numeroCuenta").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("docente").ValueKind);
    }

    [Theory]
    [InlineData("Administrador", "Administrador")]
    [InlineData("DocenteSinFicha", "Docente")]
    [InlineData("EstudianteSinFicha", "Estudiante")]
    public async Task Me_SinFicha_DocenteYEstudianteNull(string sesion, string rol)
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/auth/me", sesiones.Tokens[sesion]);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(rol, json.GetProperty("rol").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("docente").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("estudiante").ValueKind);
    }

    [Theory]
    [InlineData(DatosFalsos.InactivoId, "Estudiante")] // usuario desactivado con un token vigente
    [InlineData(9999, "Docente")]                     // usuario que ya no existe
    public async Task Me_UsuarioInactivoOInexistenteConTokenValido_401(int sub, string rol)
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/auth/me", TokensDePrueba.Crear(rol, sub));

        await Http.AssertNoAutenticadoAsync(response);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task Me_SubNoNumericoONoPositivo_401(string sub)
    {
        using var client = Cliente();
        var token = TokensDePrueba.CrearConSub(sub, "Docente");

        using var response = await Http.GetAsync(client, "/api/auth/me", token);

        await Http.AssertNoAutenticadoAsync(response);
    }

    [Fact]
    public async Task Usuarios_Admin_ListaSinPasswordHash()
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/usuarios", sesiones.Tokens["Administrador"]);
        var texto = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DatosFalsos.PasswordHash, texto, StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(texto);
        Assert.True(doc.RootElement.GetArrayLength() >= 6);
        Assert.All(doc.RootElement.EnumerateArray(), u =>
            Assert.Equal(["activo", "email", "id", "nombreCompleto", "rol", "ultimoAccesoUtc"], Http.Propiedades(u)));
    }

    [Theory]
    [InlineData("Docente", "/api/docentes/me/asignaturas", 1)]
    [InlineData("DocenteSinFicha", "/api/docentes/me/asignaturas", 0)]
    [InlineData("Estudiante", "/api/estudiantes/me/matriculas", 1)]
    [InlineData("EstudianteSinFicha", "/api/estudiantes/me/matriculas", 0)]
    public async Task Listados_ConYSinFicha(string sesion, string ruta, int elementos)
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, ruta, sesiones.Tokens[sesion]);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Array, json.ValueKind);
        Assert.Equal(elementos, json.GetArrayLength());
        if (elementos > 0)
        {
            var esperado = ruta.Contains("docentes", StringComparison.Ordinal)
                ? new[] { "codigo", "estudiantesMatriculados", "id", "nombre", "periodo", "seccion" }
                : new[] { "asignaturaId", "codigo", "estado", "nombre", "periodo", "seccion" };
            Assert.Equal(esperado, Http.Propiedades(json[0]));
        }
    }

    [Fact]
    public async Task UnTokenCreadoConLaClaveDePrueba_EsAceptado()
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/usuarios", TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("administrador")]
    [InlineData("ADMINISTRADOR")]
    [InlineData("Administrador ")]
    [InlineData("Admin")]
    public async Task RolConOtraGrafia_403(string rol)
    {
        using var client = Cliente();

        using var response = await Http.GetAsync(client, "/api/usuarios", TokensDePrueba.Crear(rol, DatosFalsos.AdminId));

        await Http.AssertProblemAsync(response, HttpStatusCode.Forbidden, Http.DetalleProhibido);
    }
}
