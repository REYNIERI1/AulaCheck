using AulaCheck.Api.Contracts;
using AulaCheck.Api.Validacion;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Common;
using AulaCheck.Application.Zoom;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Reunión simulada, simulador de eventos, participaciones, participantes no identificados y línea de tiempo de una
/// sesión (Fase 7). Solo Administrador o el Docente de la asignatura (un Estudiante recibe 403; una sesión de otro
/// docente, 404). Hoy la única fuente es un SIMULADOR (<c>ZoomSimulator</c>): no existe ninguna conexión real con Zoom.
/// </summary>
/// <remarks>
/// Los errores 404, 409 y 422 son ProblemDetails con la extensión <c>codigo</c> cuando aplica (p. ej.
/// <c>SESION_NO_ACTIVA</c>). Orden de comprobación: 401/403 → 400 → 404 → 422 → 409.
/// </remarks>
[ApiController]
[Route("api/sesiones/{id:int}")]
[Authorize(Roles = MapeoSesiones.RolesGestion)]
public sealed partial class ZoomSesionesController(IngestaZoomService zoom, ILogger<ZoomSesionesController> logger) : ControllerBase
{
    private const string RutaObtenerReunion = "ObtenerReunionSesion";

    /// <summary>
    /// Registra la reunión simulada de la sesión (programada o en curso). El cuerpo es opcional
    /// (<c>{ "idReunionExterna": "…" }</c>); si se omite el identificador, se genera <c>SIM-ZOOM-S{id}-{8 hex}</c>.
    /// </summary>
    /// <response code="201">Reunión registrada; <c>Location</c> apunta a <c>GET /api/sesiones/{id}/reunion</c>.</response>
    /// <response code="400">Identificador externo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>REUNION_EXISTENTE</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c> (finalizada, procesada o cancelada).</response>
    [HttpPost("reunion")]
    [ProducesResponseType<ReunionResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<ReunionResponse>> CrearReunion(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CrearReunionRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.CrearReunionAsync(id, request?.IdReunionExterna, solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? CreatedAtRoute(RutaObtenerReunion, new { id }, MapeoZoom.Mapear(resultado.Valor!))
            : this.Problema(resultado);
    }

    /// <summary>Obtiene la reunión simulada de la sesión.</summary>
    /// <response code="200">La reunión.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión no existe, es de otro docente o no tiene reunión.</response>
    [HttpGet("reunion", Name = RutaObtenerReunion)]
    [ProducesResponseType<ReunionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ReunionResponse>> ObtenerReunion(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.ObtenerReunionAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Ejecuta un escenario del simulador sobre la reunión de la sesión (en curso o finalizada) e ingiere sus eventos.
    /// Cuerpo opcional: <c>{ "modo": "Escalado"|"Real" }</c> (por defecto <c>Escalado</c>).
    /// </summary>
    /// <response code="200">Resultado de la ingesta.</response>
    /// <response code="400">Modo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión, su reunión o el escenario no existen.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c> (reintentable) o <c>CONFLICTO_IDEMPOTENCIA</c> (no reintentable).</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c>, <c>REUNION_NO_CORRESPONDE</c>, <c>LIMITE_EVENTOS</c> o <c>CONTEXTO_INVALIDO</c>.</response>
    /// <response code="500">El simulador no pudo leer sus datos.</response>
    [HttpPost("simulador/zoom/escenarios/{nombre}")]
    [ProducesResponseType<IngestaResultadoResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<ActionResult<IngestaResultadoResponse>> EjecutarEscenario(
        int id,
        string nombre,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EjecutarEscenarioRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        try
        {
            var resultado = await zoom.EjecutarEscenarioAsync(id, nombre, MapeoZoom.Modo(request?.Modo), solicitante, cancellationToken);
            return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
        }
        catch (ProveedorReunionException ex)
        {
            return ErrorSimulador(ex);
        }
    }

    /// <summary>
    /// Genera eventos aleatorios reproducibles (misma semilla y mismo contexto → mismos eventos) para la reunión de la
    /// sesión e ingiere el lote.
    /// </summary>
    /// <response code="200">Resultado de la ingesta.</response>
    /// <response code="400">Parámetros fuera de los límites.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión o su reunión no existen.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c> (reintentable) o <c>CONFLICTO_IDEMPOTENCIA</c> (no reintentable).</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c>, <c>REUNION_NO_CORRESPONDE</c>, <c>LIMITE_EVENTOS</c> o <c>CONTEXTO_INVALIDO</c>.</response>
    /// <response code="500">El simulador no pudo generar los eventos.</response>
    [HttpPost("simulador/zoom/aleatorio")]
    [ProducesResponseType<IngestaResultadoResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<ActionResult<IngestaResultadoResponse>> EjecutarAleatorio(
        int id,
        [FromBody] AleatorioRequest request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        try
        {
            var resultado = await zoom.EjecutarAleatorioAsync(
                id,
                new SolicitudAleatoria(
                    request.Semilla!.Value,
                    request.Participantes!.Value,
                    request.PorcentajeNoIdentificados!.Value,
                    request.ReconexionesMaximas!.Value,
                    MapeoZoom.Modo(request.Modo)),
                solicitante,
                cancellationToken);
            return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
        }
        catch (ProveedorReunionException ex)
        {
            return ErrorSimulador(ex);
        }
    }

    /// <summary>
    /// Reprocesa las participaciones de la sesión (en curso o finalizada) a partir de sus eventos aceptados, vínculos,
    /// matrículas activas y horarios reales. Idempotente. Sin cuerpo.
    /// </summary>
    /// <response code="200">Resultado (<c>recibidos</c> = 0).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión o su reunión no existen.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c>.</response>
    [HttpPost("participaciones/reprocesar")]
    [ProducesResponseType<IngestaResultadoResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<IngestaResultadoResponse>> Reprocesar(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.ReprocesarAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Participaciones (intervalos de conexión) de la sesión, por estudiante.</summary>
    /// <response code="200">Participaciones (lista vacía si no hay).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    [HttpGet("participaciones")]
    [ProducesResponseType<IReadOnlyList<ParticipacionEstudianteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<ParticipacionEstudianteResponse>>> Participaciones(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.ListarParticipacionesAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(resultado.Valor!.Select(MapeoZoom.Mapear).ToList()) : this.Problema(resultado);
    }

    /// <summary>
    /// Participantes de la reunión sin identificar (con su correo, para poder vincularlos). Lista vacía si la sesión no
    /// tiene reunión.
    /// </summary>
    /// <response code="200">Participantes no identificados.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    [HttpGet("participantes-no-identificados")]
    [ProducesResponseType<IReadOnlyList<ParticipanteNoIdentificadoResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<ParticipanteNoIdentificadoResponse>>> NoIdentificados(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.ListarNoIdentificadosAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(resultado.Valor!.Select(MapeoZoom.Mapear).ToList()) : this.Problema(resultado);
    }

    /// <summary>
    /// Vincula a mano un participante no identificado con un estudiante activo y matriculado en la asignatura (sesión en
    /// curso o finalizada). Reconstruye sus intervalos y lo audita (<c>ParticipanteVinculado</c>). No se puede deshacer.
    /// </summary>
    /// <response code="200">Resultado (<c>recibidos</c> = 0).</response>
    /// <response code="400">Identificador del participante o cuerpo no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión, su reunión o el participante no existen.</response>
    /// <response code="409"><c>PARTICIPANTE_YA_IDENTIFICADO</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c> o <c>ESTUDIANTE_NO_MATRICULADO</c>.</response>
    [HttpPost("participantes-no-identificados/{idParticipante}/vincular")]
    [ProducesResponseType<IngestaResultadoResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<IngestaResultadoResponse>> Vincular(
        int id,
        string idParticipante,
        [FromBody] VincularParticipanteRequest request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.VincularAsync(id, idParticipante, request.EstudianteId!.Value, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Línea de tiempo: todos los eventos de la reunión (incluidos los rechazados), en orden cronológico y sin correo.
    /// Lista vacía si la sesión no tiene reunión.
    /// </summary>
    /// <response code="200">Eventos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    [HttpGet("linea-tiempo")]
    [ProducesResponseType<IReadOnlyList<EventoLineaTiempoResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<EventoLineaTiempoResponse>>> LineaTiempo(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await zoom.LineaTiempoAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(resultado.Valor!.Select(MapeoZoom.Mapear).ToList()) : this.Problema(resultado);
    }

    /// <summary>Error del simulador sin respuesta propia: 500 genérico, sin rutas ni datos personales.</summary>
    private ObjectResult ErrorSimulador(ProveedorReunionException ex)
    {
        LogErrorSimulador(logger, ex.CodigoEfectivo ?? "SIN_CODIGO");
        return MapeoZoom.ErrorSimulador(this);
    }

    [LoggerMessage(EventId = 7101, Level = LogLevel.Warning, Message = "El simulador de Zoom fallo. Codigo={Codigo}")]
    private static partial void LogErrorSimulador(ILogger logger, string codigo);
}

/// <summary>Escenarios del simulador de Zoom (Administrador y Docente). Hoy la fuente es un SIMULADOR.</summary>
[ApiController]
[Route("api/simulador/zoom/escenarios")]
[Authorize(Roles = MapeoSesiones.RolesGestion)]
public sealed partial class SimuladorZoomController(IngestaZoomService zoom, ILogger<SimuladorZoomController> logger) : ControllerBase
{
    /// <summary>Lista los escenarios disponibles en el simulador.</summary>
    /// <response code="200">Escenarios, por nombre.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="500">El simulador no pudo leer sus datos.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<EscenarioResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public ActionResult<IReadOnlyList<EscenarioResponse>> Listar()
    {
        try
        {
            return Ok(zoom.ListarEscenarios()
                .Select(e => new EscenarioResponse(e.Nombre, e.Descripcion, e.DuracionNominalMinutos, e.Participantes, e.Eventos))
                .ToList());
        }
        catch (ProveedorReunionException ex)
        {
            LogErrorSimulador(logger, ex.CodigoEfectivo ?? "SIN_CODIGO");
            return MapeoZoom.ErrorSimulador(this);
        }
    }

    [LoggerMessage(EventId = 7102, Level = LogLevel.Warning, Message = "El simulador de Zoom fallo al listar escenarios. Codigo={Codigo}")]
    private static partial void LogErrorSimulador(ILogger logger, string codigo);
}

/// <summary>
/// Ingesta genérica de eventos normalizados (solo Administrador). Hoy el único proveedor es un SIMULADOR
/// (<c>ZoomSimulator</c>); una integración real futura solo tendría que enviar los mismos eventos.
/// </summary>
[ApiController]
[Route("api/integraciones/zoom/eventos")]
[Authorize(Roles = MapeoSesiones.RolAdministrador)]
public sealed class IntegracionesZoomController(IngestaZoomService zoom) : ControllerBase
{
    /// <summary>
    /// Ingiere un lote de eventos de una reunión registrada (máximo 256 KB y 500 eventos). Los duplicados no se
    /// guardan; los eventos fuera de la ventana se guardan como rechazados.
    /// </summary>
    /// <response code="200">Resultado de la ingesta.</response>
    /// <response code="400">Cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">No existe una reunión con ese proveedor e identificador.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c> (reintentable) o <c>CONFLICTO_IDEMPOTENCIA</c> (no reintentable).</response>
    /// <response code="413">El cuerpo supera 256 KB.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c> o <c>LIMITE_EVENTOS</c>.</response>
    [HttpPost]
    [LimiteCuerpo(CodigosZoom.MaxBytesCuerpo)]
    [ProducesResponseType<IngestaResultadoResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<IngestaResultadoResponse>> Ingerir([FromBody] IngestaEventosRequest request, CancellationToken cancellationToken)
    {
        var lote = new LoteEventosReunion(
            request.Proveedor!,
            request.IdReunionExterna!,
            request.Eventos!
                .Select(e => new EventoReunionExterno(
                    MapeoZoom.Tipo(e.Tipo!),
                    e.IdParticipante!,
                    e.NombreMostrado!,
                    e.Email,
                    ConZonaHorariaAttribute.AUtc(e.OcurridoEnUtc!.Value)))
                .ToList());

        var resultado = await zoom.IngerirAsync(lote, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoZoom.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }
}
