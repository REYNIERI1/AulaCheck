using AulaCheck.Application.Academico;
using AulaCheck.Application.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AulaCheck.Application;

/// <summary>Registro de los servicios de la capa de aplicación.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registra los casos de uso (autenticación, sesiones y gestión académica) y el reloj del sistema (<see cref="TimeProvider"/>).
    /// Las opciones (<see cref="JwtOptions"/>, <see cref="AuthOptions"/>) las enlaza la API desde la configuración.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AuthService>();
        services.AddScoped<SesionService>();

        // Gestión académica (Fase 4, parte B).
        services.AddScoped<AsignaturasService>();
        services.AddScoped<EstudiantesService>();
        services.AddScoped<MatriculasService>();

        return services;
    }
}
