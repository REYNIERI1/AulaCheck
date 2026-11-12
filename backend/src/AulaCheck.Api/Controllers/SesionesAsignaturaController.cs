using System.Globalization;
using AulaCheck.Api.Contracts;
using AulaCheck.Application.Sesiones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Sesiones y parámetros de asistencia de una asignatura (Fase 6). Crear sesiones (individuales o recurrentes) y leer
/// los parámetros: Administrador o el Docente de la asignatura (ajena → 404). Cambiar los parámetros: solo
/// Administrador. Un Estudiante recibe 403.
/// </summary>
[ApiController]
[Route("api/asignaturas/{id:int}")]
[Authorize]
public sealed class SesionesAsignaturaController : ControllerBase
{
    /// <summary>
    /// Crea una sesión programada. Cada parámetro omitido toma el predeterminado vigente de la asignatura y se copia a
    /// la sesión (<c>parametrosPersonalizados = true</c> si se envió al menos uno).
    /// </summary>
    /// <param name="id">Id de la asignatura.</param>
    /// <param name="request">Datos de la sesión.</param>
    /// <param name="sesiones">Servicio de sesiones.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="201">Sesión creada; <c>Location</c> apunta a <c>/api/sesiones/{id}</c>.</response>
    /// <response code="400">Datos no válidos (incluye fechas sin zona y duración fuera de 15 a 480 minutos).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La asignatura no existe, o es de otro docente.</response>
    /// <response code="409"><c>CONFLICTO_HORARIO</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>ASIGNATURA_INACTIVA</c> o <c>INICIO_EN_PASADO</c>.</response>
    [HttpPost("sesiones")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> CrearSesion(
        int id,
        [FromBody] SesionRequest request,
        [FromServices] SesionesClaseService sesiones,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.CrearAsync(id, SesionesController.Datos(request), solicitante, cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var creada = MapeoSesiones.Mapear(resultado.Valor!);
        return CreatedAtRoute(MapeoSesiones.RutaObtenerSesion, new { id = creada.Id }, creada);
    }

    /// <summary>
    /// Programación recurrente: una sesión por cada fecha del rango cuyo día esté en <c>diasSemana</c>, a
    /// <c>horaInicio</c> hora local de la zona académica (<c>Sesiones:ZonaHoraria</c>), convertida a UTC. Todo o nada:
    /// si cualquier sesión choca con otra existente, no se crea ninguna.
    /// </summary>
    /// <param name="id">Id de la asignatura.</param>
    /// <param name="request">Datos de la recurrencia.</param>
    /// <param name="sesiones">Servicio de sesiones.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="201">Serie creada; <c>Location</c> apunta a <c>/api/sesiones?serieId={serieId}</c>.</response>
    /// <response code="400">Datos no válidos (rango de más de 183 días, días repetidos o no válidos, ninguna sesión generada…).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La asignatura no existe, o es de otro docente.</response>
    /// <response code="409"><c>CONFLICTO_HORARIO</c> (hasta 20 conflictos en el <c>detail</c>) u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>LIMITE_RECURRENCIA</c>, <c>HORA_LOCAL_INVALIDA</c>, <c>ASIGNATURA_INACTIVA</c> o <c>INICIO_EN_PASADO</c>.</response>
    [HttpPost("sesiones/recurrentes")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SerieSesionesResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<SerieSesionesResponse>> CrearRecurrencia(
        int id,
        [FromBody] RecurrenciaRequest request,
        [FromServices] SesionesClaseService sesiones,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var datos = new DatosRecurrencia(
            request.Titulo,
            request.FechaInicio!.Value,
            request.FechaFin!.Value,
            request.DiasSemana!,
            TimeOnly.ParseExact(request.HoraInicio!, "HH:mm", CultureInfo.InvariantCulture),
            request.DuracionMinutos!.Value,
            request.ToleranciaMinutos,
            request.PorcentajeMinimo);
        var resultado = await sesiones.CrearRecurrenciaAsync(id, datos, solicitante, cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var serie = resultado.Valor!;
        var respuesta = new SerieSesionesResponse(serie.SerieId, serie.Sesiones.Count, serie.Sesiones.Select(MapeoSesiones.Mapear).ToList());
        return Created($"/api/sesiones?serieId={serie.SerieId.ToString("D", CultureInfo.InvariantCulture)}", respuesta);
    }

    /// <summary>Parámetros de asistencia predeterminados de la asignatura.</summary>
    /// <param name="id">Id de la asignatura.</param>
    /// <param name="parametros">Servicio de parámetros.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Los parámetros.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La asignatura no existe, o es de otro docente.</response>
    [HttpGet("parametros-asistencia")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<ParametrosAsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ParametrosAsistenciaResponse>> ObtenerParametros(
        int id,
        [FromServices] ParametrosAsistenciaService parametros,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await parametros.ObtenerAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Cambia los parámetros de asistencia predeterminados. No modifica ninguna sesión existente: solo afecta a las que
    /// se creen después.
    /// </summary>
    /// <param name="id">Id de la asignatura.</param>
    /// <param name="request">Parámetros nuevos (ambos obligatorios).</param>
    /// <param name="parametros">Servicio de parámetros.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Parámetros actualizados.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura no existe.</response>
    [HttpPut("parametros-asistencia")]
    [Authorize(Roles = MapeoSesiones.RolAdministrador)]
    [ProducesResponseType<ParametrosAsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ParametrosAsistenciaResponse>> ActualizarParametros(
        int id,
        [FromBody] ParametrosAsistenciaRequest request,
        [FromServices] ParametrosAsistenciaService parametros,
        CancellationToken cancellationToken)
    {
        var resultado = await parametros.ActualizarAsync(
            id,
            request.ToleranciaMinutosPredeterminada!.Value,
            request.PorcentajeMinimoPredeterminado!.Value,
            cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    private static ParametrosAsistenciaResponse Mapear(ParametrosAsistencia p)
        => new(p.ToleranciaMinutosPredeterminada, p.PorcentajeMinimoPredeterminado);
}
