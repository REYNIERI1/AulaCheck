using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AulaCheck.IntegrationTests;

/// <summary>
/// Hospeda la API en memoria (TestServer) con el entorno Development. No abre ningún puerto real,
/// no usa base de datos ni certificados.
/// </summary>
public sealed class AulaCheckApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
    }
}
