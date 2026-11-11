using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.Infrastructure.Repositories;
using AulaCheck.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AulaCheck.Infrastructure;

/// <summary>Registro de los servicios de infraestructura.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registra los servicios de infraestructura: seguridad (hash de contraseñas y emisión de JWT),
    /// persistencia y repositorios/consultas.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions();
        services.TryAddSingleton(TimeProvider.System);

        // Seguridad.
        services.AddSingleton<IPasswordHasher, PasswordHasherService>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        // Persistencia (EF Core + SQL Server, base AulaCheckDB).
        // La siembra demo se activa por configuración (Database:SeedDemoData), no por el entorno.
        services.AddPersistence(configuration);

        // Repositorios y consultas (por petición, como el DbContext).
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IPerfilesAcademicos, PerfilesAcademicos>();
        services.AddScoped<IConsultasUsuarios, ConsultasUsuarios>();
        services.AddScoped<IConsultasAcademicas, ConsultasAcademicas>();

        return services;
    }
}
