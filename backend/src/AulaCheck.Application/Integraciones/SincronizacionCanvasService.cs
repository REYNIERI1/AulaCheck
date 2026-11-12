using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Integraciones;

/// <summary>
/// Sincronización académica con Canvas (hoy, con el SIMULADOR <c>CanvasSimulator</c>; no hay conexión real). Solo
/// conoce el puerto <see cref="ICanvasProvider"/> y los tipos neutrales. La autorización (solo Administrador) la
/// aplica la API.
/// </summary>
/// <remarks>
/// Flujo (regla 7 del contrato):
/// <list type="number">
/// <item>Registra la bitácora <c>EnCurso</c> (confirmada).</item>
/// <item>Lee la instantánea y la valida (regla 6). Si falla: <c>Fallida</c>, sin tocar los datos académicos.</item>
/// <item>Abre una transacción con un bloqueo exclusivo sin espera. Si se niega: <c>Fallida</c> y conflicto (409).
/// Si se obtiene, marca como interrumpidas las demás ejecuciones que sigan <c>EnCurso</c>.</item>
/// <item>Lee el estado local, planifica (<see cref="PlanificadorSincronizacion"/>), aplica y cierra la bitácora como
/// <c>Exitosa</c> dentro de la misma transacción, y confirma.</item>
/// <item>Ante un error, revierte y cierra la bitácora como <c>Fallida</c> con un error genérico.</item>
/// </list>
/// </remarks>
public sealed partial class SincronizacionCanvasService(
    ICanvasProvider proveedor,
    IBitacoraSincronizaciones bitacora,
    IEjecucionExclusiva ejecucion,
    ILectorEstadoLocalCanvas lector,
    IAplicadorSincronizacionCanvas aplicador,
    IOptions<SincronizacionCanvasOptions> opciones,
    TimeProvider timeProvider,
    ILogger<SincronizacionCanvasService> logger)
{
    /// <summary>Tipo de sincronización que se registra en la bitácora.</summary>
    public const string TipoAcademica = "Academica";

    /// <summary>Recurso del bloqueo de aplicación (<c>sp_getapplock</c>).</summary>
    public const string RecursoBloqueo = "AulaCheck:CanvasSync";

    /// <summary>Longitud máxima del periodo.</summary>
    public const int PeriodoMaxLength = 20;

    /// <summary>Detalle del 409.</summary>
    public const string MensajeEnCurso = "Ya hay otra sincronización con Canvas en curso. Intente de nuevo cuando termine.";

    /// <summary>Ejecuta la sincronización del periodo.</summary>
    /// <returns>
    /// <see cref="TipoResultado.Creado"/> con la ejecución registrada (incluso si es <c>Fallida</c>);
    /// <see cref="TipoResultado.Conflicto"/> si otra sincronización tenía el bloqueo (también queda registrada como
    /// <c>Fallida</c>); <see cref="TipoResultado.Validacion"/> si el periodo no es válido.
    /// </returns>
    public async Task<Resultado<SincronizacionDetalle>> SincronizarAsync(string? periodo, CancellationToken cancellationToken = default)
    {
        var periodoNormalizado = periodo?.Trim();
        if (string.IsNullOrEmpty(periodoNormalizado) || periodo!.Length > PeriodoMaxLength)
        {
            return Resultado<SincronizacionDetalle>.Validacion(new Dictionary<string, string[]>
            {
                ["Periodo"] = ["El periodo es obligatorio y no puede superar 20 caracteres."],
            });
        }

        var nombreProveedor = proveedor.Proveedor;
        var inicio = Ahora();
        var id = await bitacora.RegistrarInicioAsync(
            nombreProveedor,
            TipoAcademica,
            inicio,
            new DetalleSincronizacionJson(periodoNormalizado, ResumenSincronizacion.Vacio, [], []).Serializar(),
            cancellationToken);
        LogInicio(logger, id, nombreProveedor);

        try
        {
            // 1. Instantánea y validaciones previas (sin tocar los datos académicos).
            InstantaneaCanvas? instantanea = null;
            IReadOnlyList<IncidenciaSincronizacion> erroresPrevios;
            try
            {
                instantanea = await proveedor.ObtenerInstantaneaAsync(periodoNormalizado, cancellationToken);
                erroresPrevios = ValidadorInstantanea.Validar(instantanea, periodoNormalizado, nombreProveedor);
            }
            catch (ProveedorExternoException ex)
            {
                // El mensaje del proveedor no lleva rutas ni datos personales (contrato del puerto).
                erroresPrevios = [Incidencia(CodigosSincronizacion.LecturaFallida, $"No se pudo leer la instantánea del proveedor: {ex.Message}")];
            }

            if (erroresPrevios.Count > 0)
            {
                LogAbortada(logger, id, erroresPrevios.Count);
                return await CerrarFallidaAsync(id, periodoNormalizado, erroresPrevios, cancellationToken);
            }

            // 2. Transacción con bloqueo exclusivo.
            var umbral = new UmbralRetiro(opciones.Value.UmbralRetiroPorcentaje, opciones.Value.UmbralRetiroMinimo);
            var consulta = PlanificadorSincronizacion.ConsultaPara(instantanea!, nombreProveedor, periodoNormalizado);
            var ejecutada = await ejecucion.EjecutarAsync(
                RecursoBloqueo,
                ct => AplicarAsync(id, periodoNormalizado, instantanea!, consulta, umbral, ct),
                cancellationToken);

            if (ejecutada.BloqueoObtenido && ejecutada.Valor is null)
            {
                // Con el bloqueo obtenido, el trabajo no devuelve plan cuando la bitácora ya no estaba EnCurso. Se
                // vuelve a leer antes de responder: si ya está Exitosa (p. ej. un intento anterior de la estrategia de
                // reintentos confirmó la transacción y falló solo el acuse del COMMIT), se devuelve ese detalle y no un
                // 409 falso. Si está Fallida, otra ejecución la marcó como interrumpida: 409, como dice el contrato.
                var actual = await bitacora.ObtenerAsync(id, TipoAcademica, cancellationToken);
                if (actual?.Resultado == ResultadoSincronizacion.Exitosa)
                {
                    LogYaExitosa(logger, id);
                    return Resultado<SincronizacionDetalle>.Creado(ConsultaSincronizacionesService.Mapear(actual));
                }
            }

            if (!ejecutada.BloqueoObtenido || ejecutada.Valor is null)
            {
                // Otra ejecución tenía el bloqueo, o esta ya fue cerrada como interrumpida por otra. El cierre es
                // condicional: si ya estaba cerrada (interrumpida), no se pisa su detalle.
                LogRechazada(logger, id);
                await bitacora.CerrarAsync(
                    id,
                    ResultadoSincronizacion.Fallida,
                    Ahora(),
                    new DetalleSincronizacionJson(
                        periodoNormalizado,
                        ResumenSincronizacion.Vacio,
                        [Incidencia(CodigosSincronizacion.SincronizacionEnCurso, "Rechazada: otra sincronización en curso.")],
                        []).Serializar(),
                    cancellationToken);
                return Resultado<SincronizacionDetalle>.Conflicto(MensajeEnCurso);
            }

            var plan = ejecutada.Valor;
            LogExitosa(logger, id, plan.Errores.Count, plan.Advertencias.Count);
            return await DetalleAsync(id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await CerrarFallidaAsync(id, periodoNormalizado, [Incidencia(CodigosSincronizacion.Cancelada, "La petición se canceló; no se aplicó ningún cambio.")], CancellationToken.None);
            throw;
        }
        catch (ConflictoConcurrenteException)
        {
            LogConflicto(logger, id);
            return await CerrarFallidaAsync(
                id,
                periodoNormalizado,
                [Incidencia(CodigosSincronizacion.ConflictoConcurrente, "Una modificación simultánea de los datos académicos impidió aplicar los cambios; no se aplicó ninguno.")],
                CancellationToken.None);
        }
#pragma warning disable CA1031 // Cualquier error inesperado se registra en la bitácora como Fallida (contrato).
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Solo el tipo: el mensaje podría incluir datos (p. ej. valores de SQL).
            LogError(logger, id, ex.GetType().Name);
            return await CerrarFallidaAsync(
                id,
                periodoNormalizado,
                [Incidencia(CodigosSincronizacion.ErrorInesperado, "Ocurrió un error inesperado; no se aplicó ningún cambio.")],
                CancellationToken.None);
        }
    }

    /// <summary>Trabajo dentro de la transacción con el bloqueo obtenido (se puede repetir si hay reintentos).</summary>
    private async Task<TrabajoExclusivo<PlanSincronizacion?>> AplicarAsync(
        int id,
        string periodo,
        InstantaneaCanvas instantanea,
        ConsultaEstadoLocalCanvas consulta,
        UmbralRetiro umbral,
        CancellationToken cancellationToken)
    {
        // Si otra ejecución ya cerró esta como interrumpida, no se aplica nada.
        if (!await bitacora.EstaEnCursoAsync(id, cancellationToken))
        {
            return new TrabajoExclusivo<PlanSincronizacion?>(false, null);
        }

        var interrumpidas = await bitacora.MarcarInterrumpidasAsync(TipoAcademica, id, Ahora(), MarcarInterrumpida, cancellationToken);
        if (interrumpidas > 0)
        {
            LogInterrumpidas(logger, id, interrumpidas);
        }

        var estado = await lector.LeerAsync(consulta, cancellationToken);
        var plan = PlanificadorSincronizacion.Planificar(instantanea, estado, umbral);
        var ahora = Ahora();
        if (plan.TieneCambios)
        {
            await aplicador.AplicarAsync(plan, proveedor.Proveedor, ahora, cancellationToken);
        }

        // El cierre Exitosa forma parte de la transacción: o se confirman los cambios y la bitácora, o nada.
        var detalle = new DetalleSincronizacionJson(periodo, plan.Resumen, plan.Errores, plan.Advertencias).Serializar();
        if (!await bitacora.CerrarAsync(id, ResultadoSincronizacion.Exitosa, ahora, detalle, cancellationToken))
        {
            // El cierre es condicional (solo si sigue EnCurso). Si otra petición la cerró mientras tanto, se revierten
            // los cambios: nunca se confirman datos con una bitácora que no sea Exitosa.
            return new TrabajoExclusivo<PlanSincronizacion?>(false, null);
        }

        return new TrabajoExclusivo<PlanSincronizacion?>(true, plan);
    }

    private static string MarcarInterrumpida(string? detalleAnterior)
    {
        var anterior = DetalleSincronizacionJson.Leer(detalleAnterior);
        return new DetalleSincronizacionJson(
            anterior.Periodo,
            ResumenSincronizacion.Vacio,
            [Incidencia(CodigosSincronizacion.Interrumpida, "Interrumpida: seguía en curso cuando otra sincronización obtuvo el bloqueo.")],
            []).Serializar();
    }

    private async Task<Resultado<SincronizacionDetalle>> CerrarFallidaAsync(
        int id,
        string periodo,
        IReadOnlyList<IncidenciaSincronizacion> errores,
        CancellationToken cancellationToken)
    {
        var detalle = new DetalleSincronizacionJson(periodo, ResumenSincronizacion.Vacio, errores, []).Serializar();
        await bitacora.CerrarAsync(id, ResultadoSincronizacion.Fallida, Ahora(), detalle, cancellationToken);
        return await DetalleAsync(id, cancellationToken);
    }

    private async Task<Resultado<SincronizacionDetalle>> DetalleAsync(int id, CancellationToken cancellationToken)
    {
        var registro = await bitacora.ObtenerAsync(id, TipoAcademica, cancellationToken);
        return registro is null
            ? Resultado<SincronizacionDetalle>.NoEncontrado(ConsultaSincronizacionesService.MensajeNoEncontrada)
            : Resultado<SincronizacionDetalle>.Creado(ConsultaSincronizacionesService.Mapear(registro));
    }

    private static IncidenciaSincronizacion Incidencia(string codigo, string detalle)
        => new(codigo, EntidadesSincronizacion.Sincronizacion, null, detalle);

    private DateTime Ahora() => timeProvider.GetUtcNow().UtcDateTime;

    [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "Sincronización académica iniciada. Id={Id}, Proveedor={Proveedor}")]
    private static partial void LogInicio(ILogger logger, int id, string proveedor);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Warning, Message = "Sincronización académica abortada por la validación de la instantánea. Id={Id}, Errores={Errores}")]
    private static partial void LogAbortada(ILogger logger, int id, int errores);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Warning, Message = "Sincronización académica rechazada: otra está en curso. Id={Id}")]
    private static partial void LogRechazada(ILogger logger, int id);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Information, Message = "Sincronización académica exitosa. Id={Id}, Errores={Errores}, Advertencias={Advertencias}")]
    private static partial void LogExitosa(ILogger logger, int id, int errores, int advertencias);

    [LoggerMessage(EventId = 3005, Level = LogLevel.Warning, Message = "Sincronización académica revertida por una modificación simultánea. Id={Id}")]
    private static partial void LogConflicto(ILogger logger, int id);

    [LoggerMessage(EventId = 3006, Level = LogLevel.Error, Message = "Sincronización académica fallida por un error inesperado. Id={Id}, Tipo={TipoError}")]
    private static partial void LogError(ILogger logger, int id, string tipoError);

    [LoggerMessage(EventId = 3007, Level = LogLevel.Warning, Message = "Sincronizaciones marcadas como interrumpidas. Id={Id}, Cantidad={Cantidad}")]
    private static partial void LogInterrumpidas(ILogger logger, int id, int cantidad);

    [LoggerMessage(EventId = 3008, Level = LogLevel.Information, Message = "Sincronización académica ya registrada como exitosa (reintento tras confirmar). Id={Id}")]
    private static partial void LogYaExitosa(ILogger logger, int id);
}
