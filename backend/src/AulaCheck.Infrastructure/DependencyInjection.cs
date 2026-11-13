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
        services.AddScoped<ISesionesRepository, SesionesRepository>();
        services.AddScoped<IPerfilesAcademicos, PerfilesAcademicos>();
        services.AddScoped<IConsultasUsuarios, ConsultasUsuarios>();
        services.AddScoped<IConsultasAcademicas, ConsultasAcademicas>();

        // Gestión académica (Fase 4, parte B): repositorios y unidad de trabajo comparten el DbContext de la petición.
        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        services.AddScoped<IAsignaturasRepository, AsignaturasRepository>();
        services.AddScoped<IEstudiantesRepository, EstudiantesRepository>();
        services.AddScoped<IMatriculasRepository, MatriculasRepository>();
        services.AddScoped<IConsultasDocentes, ConsultasDocentes>();

        // Sincronización con Canvas (Fase 5): bitácora, lectura en bloque del estado local, aplicador del plan y
        // transacción con sp_getapplock. Todos comparten el DbContext de la petición.
        services.AddScoped<IBitacoraSincronizaciones, BitacoraSincronizaciones>();
        services.AddScoped<ILectorEstadoLocalCanvas, LectorEstadoLocalCanvas>();
        services.AddScoped<IAplicadorSincronizacionCanvas, AplicadorSincronizacionCanvas>();
        services.AddScoped<IEjecucionExclusiva, EjecucionExclusivaSqlServer>();

        // Sesiones de clase (Fase 6): repositorios y transacción serializada por docente (sp_getapplock con espera).
        services.AddScoped<ISesionesClaseRepository, SesionesClaseRepository>();
        services.AddScoped<IAuditoriaSesionesRepository, AuditoriaSesionesRepository>();
        services.AddScoped<IEjecucionSerializada, EjecucionSerializadaSqlServer>();

        // Ingesta de eventos de reunión (Fase 7; hoy, de un simulador): comparte el DbContext de la petición.
        services.AddScoped<IIngestaZoomRepository, IngestaZoomRepository>();

        // Motor de asistencia y ajustes manuales (Fase 8): comparte el DbContext de la petición.
        services.AddScoped<IAsistenciasRepository, AsistenciasRepository>();

        // Reportes (Fase 9, solo lectura).
        services.AddScoped<IReportesRepository, ReportesRepository>();

        return services;
    }
}
