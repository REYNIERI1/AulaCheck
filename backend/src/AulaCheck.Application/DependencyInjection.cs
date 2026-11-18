using AulaCheck.Application.Academico;
using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Auth;
using AulaCheck.Application.Integraciones;
using AulaCheck.Application.Reportes;
using AulaCheck.Application.Sesiones;
using AulaCheck.Application.Zoom;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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

        // Sincronización con Canvas (Fase 5). ICanvasProvider lo registra AddIntegrations (hoy, un simulador).
        // Las opciones (Integrations:Canvas) las enlaza la API; aquí solo se registra su validador.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SincronizacionCanvasOptions>, SincronizacionCanvasOptionsValidator>());
        services.AddScoped<SincronizacionCanvasService>();
        services.AddScoped<ConsultaSincronizacionesService>();

        // Sesiones de clase (Fase 6). Las opciones (Sesiones) las enlaza la API; aquí solo se registra su validador.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SesionesOptions>, SesionesOptionsValidator>());
        services.AddScoped<SesionesClaseService>();
        services.AddScoped<AuditoriaSesionesService>();
        services.AddScoped<ParametrosAsistenciaService>();

        // Ingesta de eventos de reunión (Fase 7). IMeetingEventSource lo registra AddIntegrations (hoy, un simulador).
        // Las opciones (Zoom) las enlaza la API; aquí solo se registra su validador.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ZoomOptions>, ZoomOptionsValidator>());
        services.AddScoped<IngestaZoomService>();

        // Reuniones reales con Jitsi as a Service (apagado por defecto). IEmisorEnlacesReunion lo registra AddIntegrations.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AulaCheck.Application.Jitsi.JitsiOptions>, AulaCheck.Application.Jitsi.JitsiOptionsValidator>());
        services.AddScoped<AulaCheck.Application.Jitsi.JitsiService>();

        // Motor de asistencia y ajustes manuales (Fase 8). Las opciones (Asistencia) las enlaza la API; aquí solo se
        // registra su validador.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AsistenciaOptions>, AsistenciaOptionsValidator>());
        services.AddScoped<AsistenciaService>();

        // Reportes, historial y exportación CSV (Fase 9, solo lectura). Las opciones (Reportes) las enlaza la API.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ReportesOptions>, ReportesOptionsValidator>());
        services.AddScoped<ReportesService>();

        return services;
    }
}
