using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Integrations.Canvas;

/// <summary>
/// Comprobación NO bloqueante al arrancar: si no se encuentra la carpeta de datos del simulador de Canvas, registra
/// una advertencia. La API arranca igual; la sincronización fallará con <c>LECTURA_FALLIDA</c> hasta que exista.
/// </summary>
internal sealed partial class CanvasSimulatorStartupCheck(
    IOptions<CanvasSimulatorOptions> opciones,
    IHostEnvironment entorno,
    ILogger<CanvasSimulatorStartupCheck> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var raiz = CanvasDataPathResolver.ResolverRaiz(opciones.Value.RutaDatos, entorno.ContentRootPath);
        if (raiz is null)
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
        Message = "Simulador de Canvas: no se encontró la carpeta de datos (Integrations:Canvas:RutaDatos = '{RutaDatos}'). La API funciona, pero la sincronización fallará con LECTURA_FALLIDA hasta que exista.")]
    private static partial void LogCarpetaNoEncontrada(ILogger logger, string rutaDatos);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Simulador de Canvas (CanvasSimulator, datos ficticios): carpeta de datos encontrada.")]
    private static partial void LogCarpetaEncontrada(ILogger logger);
}
