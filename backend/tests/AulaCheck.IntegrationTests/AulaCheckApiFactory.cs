using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AulaCheck.IntegrationTests;

/// <summary>
/// Base de las factories: hospeda la API en memoria (TestServer), sin puertos reales. Inyecta por configuración en
/// memoria una clave JWT de PRUEBA (<see cref="TokensDePrueba.ClaveBase64"/>), que tiene prioridad sobre cualquier
/// archivo de configuración, y un límite de intentos alto para que el rate limiting no interfiera.
/// </summary>
public abstract class ApiFactoryBase : WebApplicationFactory<Program>
{
    /// <summary>Logs capturados de esta instancia de la API.</summary>
    public CapturaDeLogs Logs { get; } = new();

    /// <summary>Entorno de hospedaje.</summary>
    protected virtual string Entorno => "Development";

    /// <summary>Configuración en memoria (se agrega al final: máxima prioridad).</summary>
    protected virtual Dictionary<string, string?> Configuracion() => new()
    {
        ["Jwt:SigningKey"] = TokensDePrueba.ClaveBase64,
        ["Auth:RateLimit:PermitLimit"] = "100000",
        ["Auth:RateLimit:WindowSeconds"] = "60",
    };

    /// <summary>Reemplazos de servicios para la prueba.</summary>
    protected virtual void ConfigurarServicios(IServiceCollection services)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Entorno);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Configuracion()));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(ConfigurarServicios);
    }
}

/// <summary>API en Development con sus servicios reales (las pruebas que la usan no tocan la base de datos).</summary>
public sealed class AulaCheckApiFactory : ApiFactoryBase
{
}

/// <summary>API con repositorios y consultas FALSOS (en memoria, sin base de datos).</summary>
public class FakeApiFactory : ApiFactoryBase
{
    public DatosFalsos Datos { get; } = new();

    protected override void ConfigurarServicios(IServiceCollection services)
    {
        services.RemoveAll<IUsuarioRepository>();
        services.RemoveAll<IPerfilesAcademicos>();
        services.RemoveAll<IConsultasUsuarios>();
        services.RemoveAll<IConsultasAcademicas>();
        services.AddSingleton<IUsuarioRepository>(Datos);
        services.AddSingleton<IPerfilesAcademicos>(Datos);
        services.AddSingleton<IConsultasUsuarios>(Datos);
        services.AddSingleton<IConsultasAcademicas>(Datos);
    }
}

/// <summary>API con datos falsos y un límite de 3 intentos de login por minuto.</summary>
public sealed class RateLimitApiFactory : FakeApiFactory
{
    public const int Limite = 3;

    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["Auth:RateLimit:PermitLimit"] = Limite.ToString(System.Globalization.CultureInfo.InvariantCulture);
        config["Auth:RateLimit:WindowSeconds"] = "60";
        return config;
    }
}

/// <summary>API con datos falsos y TODOS los logs habilitados (Trace), para buscar filtraciones.</summary>
public sealed class LogsTraceApiFactory : FakeApiFactory
{
    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["Logging:LogLevel:Default"] = "Trace";
        config["Logging:LogLevel:Microsoft"] = "Trace";
        config["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace";
        config["Logging:LogLevel:System"] = "Trace";
        return config;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging =>
        {
            // Sin consola (evita ruido): solo el proveedor de captura, con todos los niveles.
            logging.ClearProviders();
            logging.AddProvider(Logs);
            logging.SetMinimumLevel(LogLevel.Trace);
        });
    }
}
