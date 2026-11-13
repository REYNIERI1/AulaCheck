using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Integrations.Zoom;

/// <summary>
/// Comprobación NO bloqueante al arrancar: si no se encuentra la carpeta de escenarios del simulador de Zoom, registra
/// una advertencia. La API arranca igual; los endpoints del simulador fallarán (<c>LECTURA_FALLIDA</c>) hasta que exista.
/// La ingesta genérica de eventos no depende de estos archivos.
/// </summary>
internal sealed partial class ZoomSimulatorStartupCheck(
    IOptions<ZoomSimulatorOptions> opciones,
    IHostEnvironment entorno,
    ILogger<ZoomSimulatorStartupCheck> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var carpeta = ZoomDataPathResolver.ResolverCarpetaEscenarios(opciones.Value.RutaDatos, entorno.ContentRootPath);
        if (carpeta is null)
        {
            // Se registra solo el valor configurado (normalmente relativo), no rutas absolutas resueltas.
            LogCarpetaNoEncontrada(logger, opciones.Value.RutaDatos);
        }
        else
        {
            LogCarpetaEncontrada(logger);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Simulador de Zoom: no se encontró la carpeta de escenarios (Integrations:Zoom:RutaDatos = '{RutaDatos}', subcarpeta 'escenarios'). La API funciona, pero los escenarios del simulador fallarán con LECTURA_FALLIDA hasta que exista.")]
    private static partial void LogCarpetaNoEncontrada(ILogger logger, string rutaDatos);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Simulador de Zoom (ZoomSimulator, datos ficticios): carpeta de escenarios encontrada.")]
    private static partial void LogCarpetaEncontrada(ILogger logger);
}
