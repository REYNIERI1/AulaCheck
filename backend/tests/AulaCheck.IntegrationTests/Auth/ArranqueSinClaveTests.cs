using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>La API no arranca sin <c>Jwt:SigningKey</c> o con una clave de menos de 32 bytes, y el error no revela la clave.</summary>
public sealed class ArranqueSinClaveTests
{
    private sealed class FactorySinClave(string entorno, string clave) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = clave,
            }));
        }
    }

    [Theory]
    [InlineData("Production", "")]
    [InlineData("Production", "QaClaveCorta-31-bytes-012345678")] // 31 bytes UTF-8
    [InlineData("Development", "")]                                // la configuración en memoria anula el archivo local
    [InlineData("Development", "QaClaveCorta-x")]
    public void SinClaveOClaveCorta_LaApiNoArrancaYElErrorNoContieneLaClave(string entorno, string clave)
    {
        using var factory = new FactorySinClave(entorno, clave);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var texto = ex.ToString();
        Assert.Contains("Jwt:SigningKey", texto, StringComparison.Ordinal);
        if (clave.Length > 0)
        {
            Assert.DoesNotContain(clave, texto, StringComparison.Ordinal);
        }
    }
}
