using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AulaCheck.IntegrationTests;

/// <summary>Pruebas de <c>GET /health</c> según docs/contrato-api.md.</summary>
public class HealthEndpointTests(AulaCheckApiFactory factory) : IClassFixture<AulaCheckApiFactory>
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task GetHealth_Devuelve200ConJson()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetHealth_CuerpoCumpleElContrato()
    {
        using var client = factory.CreateClient();
        var antes = DateTimeOffset.UtcNow;

        using var response = await client.GetAsync("/health");
        var body = await ReadJsonAsync(response);
        var despues = DateTimeOffset.UtcNow;

        Assert.Equal("Healthy", body.GetProperty("status").GetString());
        Assert.Equal("AulaCheck.Api", body.GetProperty("service").GetString());
        Assert.Equal("0.1.0", body.GetProperty("version").GetString());
        Assert.Equal("Development", body.GetProperty("environment").GetString());

        // timestampUtc: ISO-8601 en UTC (sufijo Z) y reciente.
        var timestampText = body.GetProperty("timestampUtc").GetString();
        Assert.NotNull(timestampText);
        Assert.EndsWith("Z", timestampText, StringComparison.Ordinal);
        var timestamp = DateTimeOffset.Parse(timestampText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
        Assert.InRange(timestamp, antes.AddSeconds(-5), despues.AddSeconds(5));

        // Integraciones: siempre simuladas.
        var integrations = body.GetProperty("integrations");
        foreach (var nombre in new[] { "canvas", "zoom" })
        {
            var integration = integrations.GetProperty(nombre);
            Assert.Equal("Simulated", integration.GetProperty("mode").GetString());
            Assert.Contains("no hay integración real", integration.GetProperty("description").GetString(), StringComparison.Ordinal);
        }

        // Chequeos: "self" sano.
        var checks = body.GetProperty("checks").EnumerateArray().ToList();
        var self = Assert.Single(checks, c => c.GetProperty("name").GetString() == "self");
        Assert.Equal("Healthy", self.GetProperty("status").GetString());
        Assert.Equal("La API responde", self.GetProperty("description").GetString());
    }

    [Fact]
    public async Task GetHealth_PropiedadesEnCamelCase()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");
        var body = await ReadJsonAsync(response);

        Assert.Equal(
            new[] { "status", "service", "version", "environment", "timestampUtc", "integrations", "checks" },
            body.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            new[] { "canvas", "zoom" },
            body.GetProperty("integrations").EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            new[] { "mode", "description" },
            body.GetProperty("integrations").GetProperty("canvas").EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            new[] { "name", "status", "description" },
            body.GetProperty("checks")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task GetHealth_ConChequeoUnhealthy_Devuelve503()
    {
        using var unhealthyFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddHealthChecks()
                    .AddCheck("falla-de-prueba", () => HealthCheckResult.Unhealthy("Falla simulada por la prueba"))));
        using var client = unhealthyFactory.CreateClient();

        using var response = await client.GetAsync("/health");
        var body = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Unhealthy", body.GetProperty("status").GetString());

        var checks = body.GetProperty("checks").EnumerateArray().ToList();
        var falla = Assert.Single(checks, c => c.GetProperty("name").GetString() == "falla-de-prueba");
        Assert.Equal("Unhealthy", falla.GetProperty("status").GetString());
        Assert.Contains(checks, c => c.GetProperty("name").GetString() == "self" && c.GetProperty("status").GetString() == "Healthy");
    }

    [Fact]
    public async Task GetHealth_ConChequeoDegraded_Devuelve503YStatusDegraded()
    {
        using var degradedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddHealthChecks()
                    .AddCheck("degradado-de-prueba", () => HealthCheckResult.Degraded("Degradado por la prueba"))));
        using var client = degradedFactory.CreateClient();

        using var response = await client.GetAsync("/health");
        var body = await ReadJsonAsync(response);

        // El contrato indica 200 solo "si todo está sano"; la implementación trata Degraded como no sano (503).
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Degraded", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetHealth_ReflejaLaConfiguracionDeIntegrations()
    {
        using var configuredFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Integrations:CanvasMode"] = "ModoCanvasDePrueba",
                    ["Integrations:ZoomMode"] = "ModoZoomDePrueba",
                })));
        using var client = configuredFactory.CreateClient();

        using var response = await client.GetAsync("/health");
        var body = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ModoCanvasDePrueba", body.GetProperty("integrations").GetProperty("canvas").GetProperty("mode").GetString());
        Assert.Equal("ModoZoomDePrueba", body.GetProperty("integrations").GetProperty("zoom").GetProperty("mode").GetString());
    }

    [Fact]
    public async Task GetHealth_PorHttp_NoRedirigeAHttps()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost"),
        });

        using var response = await client.GetAsync("/health");

        Assert.NotEqual(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.PermanentRedirect, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
