using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.Application;

/// <summary>Registro de los servicios de la capa de aplicación.</summary>
public static class DependencyInjection
{
    /// <summary>Registra los casos de uso y servicios de aplicación (vacío en la Fase 1).</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        return services;
    }
}
