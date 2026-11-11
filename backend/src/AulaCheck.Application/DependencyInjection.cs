using AulaCheck.Application.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AulaCheck.Application;

/// <summary>Registro de los servicios de la capa de aplicación.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registra los casos de uso (autenticación) y el reloj del sistema (<see cref="TimeProvider"/>).
    /// Las opciones (<see cref="JwtOptions"/>, <see cref="AuthOptions"/>) las enlaza la API desde la configuración.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AuthService>();

        return services;
    }
}
