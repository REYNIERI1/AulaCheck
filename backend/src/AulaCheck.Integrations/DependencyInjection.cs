using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Integrations.Canvas;
using AulaCheck.Integrations.Zoom;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Integrations;

/// <summary>Registro de las fuentes de datos externas (hoy, solo simuladores; no hay integración real).</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Enlaza la sección <c>Integrations</c> y registra los simuladores:
    /// <list type="bullet">
    /// <item><see cref="ICanvasProvider"/> → <see cref="SimulatedCanvasProvider"/> (<c>CanvasSimulator</c>, archivos JSON ficticios).</item>
    /// <item><see cref="IMeetingEventSource"/> → <see cref="SimulatedZoomProvider"/> (<c>ZoomSimulator</c>, escenarios JSON
    /// ficticios y generador aleatorio reproducible).</item>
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

        // Simulador de Zoom. Las opciones se validan al arrancar (ruta no vacía y sin caracteres no válidos); que la
        // carpeta exista no bloquea el arranque: solo lo advierte ZoomSimulatorStartupCheck.
        services.AddOptions<ZoomSimulatorOptions>()
            .Bind(configuration.GetSection(ZoomSimulatorOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ZoomSimulatorOptions>, ZoomSimulatorOptionsValidator>());
        services.AddSingleton<IMeetingEventSource>(sp => new SimulatedZoomProvider(
            sp.GetRequiredService<IOptions<ZoomSimulatorOptions>>().Value,
            sp.GetRequiredService<IHostEnvironment>().ContentRootPath,
            sp.GetService<ILogger<SimulatedZoomProvider>>()));
        services.AddHostedService<ZoomSimulatorStartupCheck>();

        // Jitsi as a Service (REAL, apagado por defecto). Las opciones las valida Application.JitsiOptionsValidator.
        services.AddOptions<AulaCheck.Application.Jitsi.JitsiOptions>()
            .Bind(configuration.GetSection(AulaCheck.Application.Jitsi.JitsiOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IEmisorEnlacesReunion>(sp => new Jitsi.JaasEmisorEnlaces(
            sp.GetRequiredService<IOptions<AulaCheck.Application.Jitsi.JitsiOptions>>().Value,
            sp.GetService<TimeProvider>() ?? TimeProvider.System));

        return services;
    }
}
