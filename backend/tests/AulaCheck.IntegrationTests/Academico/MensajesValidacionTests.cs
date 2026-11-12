using System.Net;
using System.Text.Json;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// REGRESIÓN D-B2 (docs/qa/fase-4b-resultados.md): los 400 de formato y de enlace de modelos son
/// ValidationProblemDetails con mensajes en español y sin detalles internos (tipos .NET, rutas o posiciones del
/// lector JSON, textos en inglés de ASP.NET Core). Las claves de <c>errors</c> no cambian.
/// </summary>
public sealed class MensajesValidacionTests(FakeApiFactory factory) : IClassFixture<FakeApiFactory>
{
    private static readonly string Admin = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);

    private const string ValorNoValido = "El valor del campo no es válido.";
    private const string CuerpoRequerido = "El cuerpo de la petición es obligatorio.";

    private static readonly string[] Prohibidos =
        ["System.", "JSON value", "The ", "is not valid", "required", "Path:", "LineNumber", "BytePosition", "invalid", "Nullable", "Exception"];

    public static TheoryData<string, string, string?, string, string?> Casos() => new()
    {
        // metodo, ruta, cuerpo, clave de errors, mensaje exacto esperado (null = solo se valida el idioma)
        { "POST", "/api/asignaturas", """{"codigo":"QA","nombre":"N","seccion":"QA","periodo":"P","docenteId":"abc"}""", "$.docenteId", ValorNoValido },
        { "PUT", "/api/asignaturas/1001", """{"codigo":"QA","nombre":"N","seccion":"QA","periodo":"P","docenteId":"abc"}""", "$.docenteId", ValorNoValido },
        { "POST", "/api/asignaturas/1001/matriculas", """{"estudianteId":"cinco"}""", "$.estudianteId", ValorNoValido },
        { "PATCH", "/api/asignaturas/1001/estado", """{"activa":"si"}""", "$.activa", ValorNoValido },
        { "POST", "/api/asignaturas", "{ no es json", "$", ValorNoValido },
        { "POST", "/api/estudiantes", """{"numeroCuenta":"QA-1",""", "$", ValorNoValido },
        { "POST", "/api/estudiantes", "[1,2,3]", "$", ValorNoValido },
        { "POST", "/api/asignaturas", "", "", CuerpoRequerido },
        { "POST", "/api/estudiantes", "", "", CuerpoRequerido },
        { "PATCH", "/api/estudiantes/5002/estado", "", "", CuerpoRequerido },
        { "PATCH", "/api/asignaturas/1001/matriculas/5001", "", "", CuerpoRequerido },
        { "GET", "/api/asignaturas?pagina=abc", null, "pagina", null },
        { "GET", "/api/asignaturas?tamano=xyz", null, "tamano", null },
        { "GET", "/api/estudiantes?pagina=abc", null, "pagina", null },
        { "GET", "/api/estudiantes?tamano=xyz", null, "tamano", null },
        { "GET", "/api/asignaturas?activa=quiza", null, "activa", null },
        { "GET", "/api/estudiantes?activo=2", null, "activo", null },
        { "GET", "/api/asignaturas?pagina=99999999999", null, "pagina", null },
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Error400_EnEspanol_SinDetallesInternos(string metodo, string ruta, string? cuerpo, string clave, string? mensaje)
    {
        var antes = factory.Academico.Guardados;
        using var client = factory.CreateClient();

        using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, Admin, cuerpo);
        var texto = await r.Content.ReadAsStringAsync();

        Assert.True(r.StatusCode == HttpStatusCode.BadRequest, $"{(int)r.StatusCode}: {texto}");
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        Assert.All(Prohibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        Assert.Equal(antes, factory.Academico.Guardados);

        using var doc = JsonDocument.Parse(texto);
        var root = doc.RootElement;
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        var errores = root.GetProperty("errors").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(m => m.GetString()!).ToList());
        Assert.True(errores.ContainsKey(clave), $"Falta la clave '{clave}': {string.Join(", ", errores.Keys)}");
        Assert.DoesNotContain("request", errores.Keys); // ya no aparece el "Required" implícito del parámetro
        if (mensaje is not null)
        {
            Assert.Equal([mensaje], errores[clave]);
        }

        // Todo mensaje está en español.
        Assert.All(errores.Values.SelectMany(m => m), m => Assert.True(
            m.StartsWith("El ", StringComparison.Ordinal) || m.StartsWith("La ", StringComparison.Ordinal) || m.StartsWith("Se ", StringComparison.Ordinal) || m.StartsWith("Falta ", StringComparison.Ordinal),
            $"Mensaje no reconocido como español: {m}"));
    }

    [Theory]
    [InlineData("/api/asignaturas?pagina=abc", "pagina", "abc")]
    [InlineData("/api/asignaturas?tamano=xyz", "tamano", "xyz")]
    public async Task ErrorDeEnlaceDeConsulta_NombraElValorYElCampoEnEspanol(string ruta, string clave, string valor)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "GET", ruta, Admin);

        var errores = (await Http.JsonAsync(r)).GetProperty("errors").GetProperty(clave).EnumerateArray().Select(m => m.GetString()!).ToList();
        var m = Assert.Single(errores);
        Assert.Contains($"'{valor}'", m, StringComparison.Ordinal);
        Assert.Contains("no es válido", m, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LasValidacionesDeDataAnnotations_SiguenIgual()
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/estudiantes", Admin, "{}");

        var errores = (await Http.JsonAsync(r)).GetProperty("errors");
        Assert.Equal(["El número de cuenta es obligatorio."], errores.GetProperty("NumeroCuenta").EnumerateArray().Select(m => m.GetString()));
        Assert.Equal(["El correo institucional es obligatorio."], errores.GetProperty("EmailInstitucional").EnumerateArray().Select(m => m.GetString()));
    }

    [Fact]
    public async Task Login_ConJsonMalFormado_TambienEnEspanol()
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/auth/login", null, "{\"email\":");
        var texto = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.All(Prohibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
    }
}
