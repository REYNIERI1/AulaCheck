using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Integrations.Canvas;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace AulaCheck.Integrations;

/// <summary>Registro de las fuentes de datos externas (hoy, solo simuladores; no hay integración real).</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Enlaza la sección <c>Integrations</c> y registra los simuladores:
    /// <list type="bullet">
    /// <item><see cref="ICanvasProvider"/> → <see cref="SimulatedCanvasProvider"/> (<c>CanvasSimulator</c>, archivos JSON ficticios).</item>
    /// <item>El simulador de Zoom (<c>IMeetingEventSource</c>) llegará en una fase futura.</item>
    /// </list>
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IntegrationOptions>(configuration.GetSection(IntegrationOptions.SectionName));

        // Simulador de Canvas. No lee nada al registrarse; la carpeta se resuelve en cada sincronización.
        services.Configure<CanvasSimulatorOptions>(configuration.GetSection(CanvasSimulatorOptions.SectionName));
        services.AddSingleton<ICanvasProvider>(sp => new SimulatedCanvasProvider(
            sp.GetRequiredService<IOptions<CanvasSimulatorOptions>>().Value,
            sp.GetRequiredService<IHostEnvironment>().ContentRootPath));
        services.AddHostedService<CanvasSimulatorStartupCheck>();

        return services;
    }
}
