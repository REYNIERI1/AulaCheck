using System.Net;
using System.Net.Http.Json;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>
/// API con límite de 3 intentos y una IP de conexión directa simulada (el TestServer no tiene IP remota),
/// con la opción <c>Proxy:ConfiarEnCabeceraCloudflare</c> activa o no.
/// </summary>
public sealed class ProxyApiFactory(bool confiar, string conexionDirecta) : FakeApiFactory
{
    public const int Limite = 3;

    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["Auth:RateLimit:PermitLimit"] = Limite.ToString(System.Globalization.CultureInfo.InvariantCulture);
        config["Proxy:ConfiarEnCabeceraCloudflare"] = confiar ? "true" : "false";
        return config;
    }

    protected override void ConfigurarServicios(IServiceCollection services)
    {
        base.ConfigurarServicios(services);
        services.AddSingleton<IStartupFilter>(new FiltroIpDirecta(IPAddress.Parse(conexionDirecta)));
    }

    private sealed class FiltroIpDirecta(IPAddress ip) : IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(
            Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next)
            => app =>
            {
                app.Use((HttpContext context, Func<Task> sig) =>
                {
                    context.Connection.RemoteIpAddress = ip;
                    return sig();
                });
                next(app);
            };
    }
}

/// <summary>Middleware de IP real detrás de Cloudflare: efecto observable en el límite de intentos del login.</summary>
public sealed class IpClienteCloudflareTests
{
    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string? cabecera)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email = "noexiste@qa.aulacheck.test", password = "x" }),
        };
        if (cabecera is not null)
        {
            request.Headers.TryAddWithoutValidation("CF-Connecting-IP", cabecera);
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task AgotarAsync(HttpClient client, string? cabecera)
    {
        for (var i = 0; i < ProxyApiFactory.Limite; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, cabecera));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, cabecera));
    }

    [Fact]
    public async Task OpcionActivaYLoopback_ParticionaPorLaIpDeLaCabecera()
    {
        using var factory = new ProxyApiFactory(confiar: true, conexionDirecta: "127.0.0.1");
        using var client = factory.CreateClient();

        await AgotarAsync(client, "203.0.113.10");

        // Otra IP real tiene su propia cuota; la agotada sigue bloqueada.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.11"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.10"));
    }

    [Fact]
    public async Task OpcionActivaYLoopbackIPv6_AceptaIpv6EnLaCabecera()
    {
        using var factory = new ProxyApiFactory(confiar: true, conexionDirecta: "::1");
        using var client = factory.CreateClient();

        await AgotarAsync(client, "2001:db8::1");

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "2001:db8::2"));
    }

    [Fact]
    public async Task OpcionDesactivada_IgnoraLaCabeceraYTodosComparteLaParticion()
    {
        using var factory = new ProxyApiFactory(confiar: false, conexionDirecta: "127.0.0.1");
        using var client = factory.CreateClient();

        await AgotarAsync(client, "203.0.113.10");

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.11"));
    }

    [Fact]
    public async Task OpcionActivaPeroConexionNoLoopback_IgnoraLaCabecera()
    {
        using var factory = new ProxyApiFactory(confiar: true, conexionDirecta: "198.51.100.7");
        using var client = factory.CreateClient();

        await AgotarAsync(client, "203.0.113.10");

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.11"));
    }

    [Theory]
    [InlineData("no-es-una-ip")]
    [InlineData("1")]
    [InlineData("999.1.1.1")]
    [InlineData("203.0.113.10, 203.0.113.11")]
    public async Task OpcionActivaYLoopback_ConCabeceraInvalida_LaIgnora(string cabecera)
    {
        using var factory = new ProxyApiFactory(confiar: true, conexionDirecta: "127.0.0.1");
        using var client = factory.CreateClient();

        await AgotarAsync(client, cabecera);

        // Comparte la partición de loopback con las peticiones sin cabecera y con una cabecera inválida distinta.
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, null));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "otra-cosa"));
    }
}

/// <summary>API con datos falsos en el entorno "Feria" (lee appsettings.Feria.json y el resto de su configuración).</summary>
public sealed class FeriaApiFactory : FakeApiFactory
{
    protected override string Entorno => "Feria";
}

/// <summary>Entorno "Feria": sin Swagger/OpenAPI, configuración versionada válida y JWT operativo sobre HTTP.</summary>
public sealed class EntornoFeriaTests(FeriaApiFactory factory) : IClassFixture<FeriaApiFactory>
{
    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    public async Task Feria_NoExponeSwaggerNiOpenApi(string ruta)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ruta);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Feria_ConfiguracionVersionada_Y_LoginConJwtFuncionaSobreHttp()
    {
        var config = (Microsoft.Extensions.Configuration.IConfiguration)factory.Services
            .GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        Assert.Equal("AulaCheckFeria", new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(
            config["ConnectionStrings:AulaCheckDb"]).InitialCatalog);
        Assert.Equal("240", config["Jwt:ExpirationMinutes"]);
        Assert.Equal("true", config["Proxy:ConfiarEnCabeceraCloudflare"], ignoreCase: true);
        Assert.Null(config["Database:SeedPassword"]);

        using var client = factory.CreateClient();
        var token = await Http.TokenAsync(client, "admin@qa.aulacheck.test", DatosFalsos.Password);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var me = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }
}
