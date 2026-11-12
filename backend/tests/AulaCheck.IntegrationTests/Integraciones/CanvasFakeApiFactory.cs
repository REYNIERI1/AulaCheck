using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Integrations.Canvas;
using AulaCheck.Pruebas.Compartido;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AulaCheck.IntegrationTests.Integraciones;

/// <summary>
/// Fase 5: API con datos falsos (FakeApiFactory) y los puertos de la sincronización EN MEMORIA (bitácora, bloqueo,
/// lector del estado local con el equivalente de la base demo y aplicador). El proveedor es el SIMULADOR real
/// (archivos JSON del repositorio), que no toca la base. Todos los logs (Trace) se capturan.
/// </summary>
public sealed class CanvasFakeApiFactory : FakeApiFactory
{
    private static readonly Lazy<InstantaneaCanvas> Instantanea2026III = new(() => Task.Run(() =>
        new SimulatedCanvasProvider(new CanvasSimulatorOptions(), AppContext.BaseDirectory).ObtenerInstantaneaAsync("2026-III", CancellationToken.None)).GetAwaiter().GetResult());

    public CanvasFakeApiFactory()
    {
        Lector = new LectorEstadoEnMemoria(EstadoCanvasEnMemoria.Demo(Instantanea));
        Aplicador = new AplicadorEnMemoria(Lector);
        Ejecucion.Lector = Lector;
    }

    /// <summary>Instantánea del periodo por defecto, leída con el simulador.</summary>
    public static InstantaneaCanvas Instantanea => Instantanea2026III.Value;

    public BitacoraEnMemoria Bitacora { get; } = new();

    public EjecucionExclusivaEnMemoria Ejecucion { get; } = new();

    public LectorEstadoEnMemoria Lector { get; }

    public AplicadorEnMemoria Aplicador { get; }

    /// <summary>Proveedor que sustituye al simulador (null: el simulador real).</summary>
    public ICanvasProvider? Proveedor { get; set; }

    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["Logging:LogLevel:Default"] = "Trace";
        config["Logging:LogLevel:Microsoft"] = "Trace";
        config["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace";
        config["Logging:LogLevel:System"] = "Trace";
        return config;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(Logs);
            logging.SetMinimumLevel(LogLevel.Trace);
        });
    }

    protected override void ConfigurarServicios(IServiceCollection services)
    {
        base.ConfigurarServicios(services);
        services.RemoveAll<IBitacoraSincronizaciones>();
        services.RemoveAll<IEjecucionExclusiva>();
        services.RemoveAll<ILectorEstadoLocalCanvas>();
        services.RemoveAll<IAplicadorSincronizacionCanvas>();
        services.AddSingleton<IBitacoraSincronizaciones>(Bitacora);
        services.AddSingleton<IEjecucionExclusiva>(Ejecucion);
        services.AddSingleton<ILectorEstadoLocalCanvas>(Lector);
        services.AddSingleton<IAplicadorSincronizacionCanvas>(Aplicador);
        if (Proveedor is not null)
        {
            services.RemoveAll<ICanvasProvider>();
            services.AddSingleton(Proveedor);
        }
    }
}
