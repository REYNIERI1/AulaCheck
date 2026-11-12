using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Api.Validacion;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Sesiones de clase (Fase 6). Lectura: Administrador (todas), Docente (las de sus asignaturas) y Estudiante (las de
/// asignaturas con matrícula Activa); una sesión sin acceso responde 404. Escritura y auditoría: Administrador o el
/// Docente de la asignatura (un Estudiante recibe 403).
/// </summary>
/// <remarks>
/// Los errores 404, 409 y 422 son ProblemDetails con la extensión <c>codigo</c> cuando aplica (p. ej.
/// <c>TRANSICION_NO_PERMITIDA</c>) y <c>estadoActual</c> en los conflictos de estado. Orden de comprobación:
/// 401/403 → 400 → 404 → 422 → 409.
/// </remarks>
[ApiController]
[Route("api/sesiones")]
[Authorize]
public sealed class SesionesController(SesionesClaseService sesiones) : ControllerBase
{
    /// <summary>Lista las sesiones visibles para el usuario (paginado), por inicio programado e Id.</summary>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="asignaturaId">Solo las de esta asignatura.</param>
    /// <param name="estado">Solo las de este estado: <c>Programada</c>, <c>EnCurso</c>, <c>Finalizada</c>, <c>Procesada</c> o <c>Cancelada</c>.</param>
    /// <param name="desde">Inicio programado mayor o igual (instante con zona, p. ej. <c>2026-11-16T00:00:00Z</c>).</param>
    /// <param name="hasta">Inicio programado menor estricto (instante con zona).</param>
    /// <param name="serieId">Solo las de esta serie de recurrencia.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de sesiones.</response>
    /// <response code="400">Parámetros no válidos (incluye fechas sin zona).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">Rol no permitido.</response>
    [HttpGet]
    [Authorize(Roles = MapeoSesiones.RolesLectura)]
    [ProducesResponseType<PaginaResponse<SesionResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<SesionResponse>>> Listar(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La asignatura debe ser un identificador mayor que cero.")] int? asignaturaId = null,
        [FromQuery, RegularExpression(MapeoSesiones.PatronEstado, ErrorMessage = "El estado debe ser 'Programada', 'EnCurso', 'Finalizada', 'Procesada' o 'Cancelada'.")] string? estado = null,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        [FromQuery] Guid? serieId = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.ListarAsync(
            new ConsultaSesiones(
                pagina,
                tamano,
                asignaturaId,
                estado is null ? null : Enum.Parse<EstadoSesion>(estado),
                ConZonaHorariaAttribute.AUtc(desde),
                ConZonaHorariaAttribute.AUtc(hasta),
                serieId),
            solicitante,
            cancellationToken);
        return Ok(new PaginaResponse<SesionResponse>(
            resultado.Items.Select(MapeoSesiones.Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }

    /// <summary>Obtiene una sesión.</summary>
    /// <response code="200">La sesión.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">Rol no permitido.</response>
    /// <response code="404">No existe, o el usuario no tiene acceso (asignatura ajena o sin matrícula activa).</response>
    [HttpGet("{id:int}", Name = MapeoSesiones.RutaObtenerSesion)]
    [Authorize(Roles = MapeoSesiones.RolesLectura)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> ObtenerSesion(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.ObtenerAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoSesiones.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Edita una sesión programada (no cambia su asignatura). Sin cambios efectivos responde 200 y no registra
    /// auditoría. <c>null</c> en <c>toleranciaMinutos</c> o <c>porcentajeMinimo</c> copia el predeterminado vigente
    /// de la asignatura.
    /// </summary>
    /// <response code="200">Sesión editada (o sin cambios).</response>
    /// <response code="400">Datos no válidos (incluye fechas sin zona y duración fuera de 15 a 480 minutos).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>SESION_NO_EDITABLE</c> (con <c>estadoActual</c>), <c>CONFLICTO_HORARIO</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>INICIO_EN_PASADO</c>.</response>
    [HttpPut("{id:int}")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> Editar(int id, [FromBody] SesionRequest request, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.EditarAsync(id, Datos(request), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoSesiones.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Inicia una sesión programada (<c>Programada → EnCurso</c>). Sin cuerpo. La hora real la fija el servidor. Se
    /// permite desde <c>Sesiones:MinutosAnticipacionInicio</c> minutos antes del inicio programado hasta el fin
    /// programado.
    /// </summary>
    /// <response code="200">Sesión en curso.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>TRANSICION_NO_PERMITIDA</c> (con <c>estadoActual</c>), <c>DOCENTE_CON_SESION_EN_CURSO</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>FUERA_DE_VENTANA</c> o <c>ASIGNATURA_INACTIVA</c>.</response>
    [HttpPost("{id:int}/iniciar")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> Iniciar(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.IniciarAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoSesiones.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Finaliza una sesión en curso (<c>EnCurso → Finalizada</c>). Sin cuerpo. La hora real la fija el servidor; se
    /// permite antes de la hora programada.
    /// </summary>
    /// <response code="200">Sesión finalizada.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>TRANSICION_NO_PERMITIDA</c> (con <c>estadoActual</c>) u <c>OPERACION_CONCURRENTE</c>.</response>
    [HttpPost("{id:int}/finalizar")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> Finalizar(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.FinalizarAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoSesiones.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Cancela una sesión programada (<c>Programada → Cancelada</c>). El cuerpo es opcional (<c>{ "motivo": "…" }</c>,
    /// hasta 500 caracteres): se acepta vacío, con o sin <c>Content-Type</c>. Se permite con la asignatura inactiva.
    /// </summary>
    /// <response code="200">Sesión cancelada.</response>
    /// <response code="400">Motivo demasiado largo o cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>TRANSICION_NO_PERMITIDA</c> (con <c>estadoActual</c>) u <c>OPERACION_CONCURRENTE</c>.</response>
    [HttpPost("{id:int}/cancelar")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<SesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SesionResponse>> Cancelar(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelarSesionRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await sesiones.CancelarAsync(id, request?.Motivo, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoSesiones.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Auditoría de una sesión, de la más antigua a la más reciente.</summary>
    /// <param name="id">Id de la sesión.</param>
    /// <param name="auditoria">Servicio de auditoría.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Entradas de auditoría.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    [HttpGet("{id:int}/auditoria")]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<IReadOnlyList<AuditoriaSesionResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AuditoriaSesionResponse>>> Auditoria(
        int id,
        [FromServices] AuditoriaSesionesService auditoria,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await auditoria.ListarDeSesionAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? Ok(resultado.Valor!.Select(MapeoSesiones.Mapear).ToList())
            : this.Problema(resultado);
    }

    /// <summary>Datos del caso de uso a partir de una petición ya validada (fechas con zona, convertidas a UTC).</summary>
    internal static DatosSesion Datos(SesionRequest request)
        => new(
            request.Titulo,
            ConZonaHorariaAttribute.AUtc(request.InicioProgramadoUtc!.Value),
            ConZonaHorariaAttribute.AUtc(request.FinProgramadoUtc!.Value),
            request.ToleranciaMinutos,
            request.PorcentajeMinimo);
}
