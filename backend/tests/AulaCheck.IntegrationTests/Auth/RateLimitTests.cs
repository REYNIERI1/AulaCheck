using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>
/// Límite por cliente en <c>POST /api/auth/login</c>, con <c>PermitLimit</c> = 3 configurado en la prueba
/// (<see cref="RateLimitApiFactory"/>). Esta clase tiene su propia instancia de la API.
/// </summary>
public sealed class RateLimitTests(RateLimitApiFactory factory) : IClassFixture<RateLimitApiFactory>
{
    [Fact]
    public async Task Login_LaPeticionNMas1_Recibe429ConRetryAfterEnSegundosEnteros()
    {
        using var client = factory.CreateClient();

        // Las N primeras pasan el limitador (la 1.ª con credenciales válidas, las demás con un correo inexistente).
        using (var primera = await Http.LoginAsync(client, "admin@qa.aulacheck.test", DatosFalsos.Password))
        {
            Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        }

        for (var i = 2; i <= RateLimitApiFactory.Limite; i++)
        {
            using var r = await Http.LoginAsync(client, "noexiste@qa.aulacheck.test", "x");
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }

        using var excedida = await Http.LoginAsync(client, "admin@qa.aulacheck.test", DatosFalsos.Password);

        await Http.AssertProblemAsync(excedida, HttpStatusCode.TooManyRequests, Http.DetalleDemasiados);
        Assert.InRange(Http.RetryAfterSegundos(excedida), 1, 60);

        // Las peticiones inválidas (400) también cuentan y siguen bloqueadas.
        using var otra = await Http.LoginAsync(client, string.Empty, string.Empty);
        Assert.Equal(HttpStatusCode.TooManyRequests, otra.StatusCode);
        Http.RetryAfterSegundos(otra);

        // El límite es solo del login: otros endpoints siguen respondiendo.
        using var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }
}
