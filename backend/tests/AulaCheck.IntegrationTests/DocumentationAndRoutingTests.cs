using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit.Abstractions;

namespace AulaCheck.IntegrationTests;

/// <summary>Pruebas de OpenAPI, Swagger UI y rutas inexistentes.</summary>
public class DocumentationAndRoutingTests(AulaCheckApiFactory factory, ITestOutputHelper output)
    : IClassFixture<AulaCheckApiFactory>
{
    [Fact]
    public async Task OpenApi_EnDevelopment_Devuelve200EIncluyeHealth()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/health", out var health), "El documento OpenAPI no incluye la ruta /health.");
        Assert.True(health.TryGetProperty("get", out _), "La ruta /health no expone la operación GET.");
    }

    [Theory]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    public async Task SwaggerUi_EnDevelopment_Devuelve200ConHtml(string url)
    {
        using var client = factory.CreateClient(); // sigue redirecciones (p. ej. /swagger -> /swagger/index.html)

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    public async Task Documentacion_EnProduction_Devuelve404(string url)
    {
        using var productionFactory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = productionFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Health_EnProduction_ReportaElEntorno()
    {
        using var productionFactory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = productionFactory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Production", document.RootElement.GetProperty("environment").GetString());
    }

    [Fact]
    public async Task RutaInexistente_Devuelve404()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/ruta-que-no-existe");
        var body = await response.Content.ReadAsStringAsync();
        output.WriteLine($"Status: {(int)response.StatusCode}; Content-Type: {response.Content.Headers.ContentType?.ToString() ?? "(ninguno)"}; Cuerpo: {body}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RutaInexistente_ConAcceptJson_DevuelveProblemJson()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ruta-que-no-existe");
        request.Headers.Accept.ParseAdd("application/json");

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        output.WriteLine($"Status: {(int)response.StatusCode}; Content-Type: {response.Content.Headers.ContentType?.ToString() ?? "(ninguno)"}; Cuerpo: {body}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(404, document.RootElement.GetProperty("status").GetInt32());
    }
}
