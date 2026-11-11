using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.Integrations;

/// <summary>Registro de las fuentes de datos externas (hoy, solo simuladores).</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Enlaza la sección <c>Integrations</c> a <see cref="IntegrationOptions"/>.
    /// Los simuladores de Canvas y Zoom se registrarán aquí en fases futuras.
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IntegrationOptions>(configuration.GetSection(IntegrationOptions.SectionName));
        return services;
    }
}
