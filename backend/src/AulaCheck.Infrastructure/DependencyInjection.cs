using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.Infrastructure;

/// <summary>Registro de los servicios de infraestructura.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registra los servicios de infraestructura: seguridad (hash de contraseñas) y persistencia.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Seguridad.
        services.AddSingleton<IPasswordHasher, PasswordHasherService>();

        // Persistencia (EF Core + SQL Server, base AulaCheckDB).
        // La siembra demo se activa por configuración (Database:SeedDemoData), no por el entorno.
        services.AddPersistence(configuration);

        return services;
    }
}
