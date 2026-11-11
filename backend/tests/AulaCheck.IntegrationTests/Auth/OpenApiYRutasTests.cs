using System.Net;
using System.Text.Json;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>Documentación anónima, esquema de seguridad Bearer en OpenAPI y rutas inexistentes con seguridad activa.</summary>
public sealed class OpenApiYRutasTests(FakeApiFactory factory) : IClassFixture<FakeApiFactory>
{
    private async Task<JsonElement> DocumentoAsync()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await Http.JsonAsync(response);
    }

    private static bool ExigeBearer(JsonElement operacion)
        => operacion.TryGetProperty("security", out var security)
           && security.EnumerateArray().Any(req => req.TryGetProperty("Bearer", out _));

    [Theory]
    [InlineData("/health")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    public async Task DocumentacionYHealth_SonAnonimos(string ruta)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ruta);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_DefineElEsquemaBearerJwt()
    {
        var doc = await DocumentoAsync();

        var bearer = doc.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearer.GetProperty("bearerFormat").GetString());
        Assert.False(doc.TryGetProperty("security", out var global) && global.GetArrayLength() > 0, "No debe haber un requisito de seguridad global.");
    }

    [Theory]
    [InlineData("/api/auth/me", "get")]
    [InlineData("/api/usuarios", "get")]
    [InlineData("/api/docentes/me/asignaturas", "get")]
    [InlineData("/api/estudiantes/me/matriculas", "get")]
    public async Task OpenApi_EndpointsProtegidosExigenBearer(string ruta, string metodo)
    {
        var doc = await DocumentoAsync();

        var operacion = doc.GetProperty("paths").GetProperty(ruta).GetProperty(metodo);

        Assert.True(ExigeBearer(operacion), $"{metodo.ToUpperInvariant()} {ruta} no exige Bearer en OpenAPI.");
    }

    [Theory]
    [InlineData("/api/auth/login", "post")]
    [InlineData("/health", "get")]
    public async Task OpenApi_LoginYHealthNoExigenBearer(string ruta, string metodo)
    {
        var doc = await DocumentoAsync();

        var operacion = doc.GetProperty("paths").GetProperty(ruta).GetProperty(metodo);

        Assert.False(ExigeBearer(operacion), $"{metodo.ToUpperInvariant()} {ruta} no debería exigir Bearer.");
    }

    [Fact]
    public async Task OpenApi_ElLoginDocumenta200_400_401_429()
    {
        var doc = await DocumentoAsync();

        var respuestas = doc.GetProperty("paths").GetProperty("/api/auth/login").GetProperty("post").GetProperty("responses");

        Assert.Equal(["200", "400", "401", "429"], respuestas.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("/ruta-que-no-existe", false)]
    [InlineData("/api/no-existe", false)]
    [InlineData("/api/usuarios/123", false)]
    [InlineData("/api/auth/me/extra", false)]
    [InlineData("/api/no-existe", true)]
    [InlineData("/api/usuarios/123", true)]
    public async Task RutasInexistentes_404_ConYSinToken(string ruta, bool conToken)
    {
        using var client = factory.CreateClient();

        using var response = await Http.GetAsync(client, ruta, conToken ? TokensDePrueba.Crear("Estudiante", DatosFalsos.EstudianteId) : null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger")]
    public async Task Documentacion_EnProduction_404(string ruta)
    {
        using var produccion = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var client = produccion.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync(ruta);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Production_ArrancaConLaClaveDePruebaYLaSeguridadFunciona()
    {
        using var produccion = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var client = produccion.CreateClient();

        using var sinToken = await client.GetAsync("/api/usuarios");
        using var conToken = await Http.GetAsync(client, "/api/usuarios", TokensDePrueba.Crear("Estudiante", DatosFalsos.EstudianteId));

        await Http.AssertNoAutenticadoAsync(sinToken);
        await Http.AssertProblemAsync(conToken, HttpStatusCode.Forbidden, Http.DetalleProhibido);
    }
}
