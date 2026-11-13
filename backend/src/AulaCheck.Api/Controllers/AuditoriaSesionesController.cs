using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Api.Validacion;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Auditoría global de las sesiones de clase (Fase 6), solo para el Administrador.</summary>
[ApiController]
[Route("api/auditoria/sesiones")]
[Authorize(Roles = MapeoSesiones.RolAdministrador)]
public sealed class AuditoriaSesionesController(AuditoriaSesionesService auditoria) : ControllerBase
{
    /// <summary>Lista la auditoría (paginado), de la más reciente a la más antigua.</summary>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="asignaturaId">Solo las de sesiones de esta asignatura.</param>
    /// <param name="sesionId">Solo las de esta sesión.</param>
    /// <param name="usuarioId">Solo las de este usuario.</param>
    /// <param name="accion">Solo las de esta acción: <c>Creada</c>, <c>Modificada</c>, <c>Iniciada</c>, <c>Finalizada</c> o <c>Cancelada</c>.</param>
    /// <param name="desde">Fecha mayor o igual (instante con zona).</param>
    /// <param name="hasta">Fecha menor estricta (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de entradas de auditoría.</response>
    /// <response code="400">Parámetros no válidos (incluye fechas sin zona).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    [HttpGet]
    [ProducesResponseType<PaginaResponse<AuditoriaSesionResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<AuditoriaSesionResponse>>> Listar(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La asignatura debe ser un identificador mayor que cero.")] int? asignaturaId = null,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La sesión debe ser un identificador mayor que cero.")] int? sesionId = null,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "El usuario debe ser un identificador mayor que cero.")] int? usuarioId = null,
        [FromQuery, RegularExpression(MapeoSesiones.PatronAccion, ErrorMessage = "La acción debe ser 'Creada', 'Modificada', 'Iniciada', 'Finalizada', 'Cancelada', 'ParticipanteVinculado', 'AsistenciaProcesada' o 'AsistenciaRecalculada'.")] string? accion = null,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        var resultado = await auditoria.ListarAsync(
            new ConsultaAuditoriaSesiones(
                pagina,
                tamano,
                asignaturaId,
                sesionId,
                usuarioId,
                accion is null ? null : Enum.Parse<AccionAuditoriaSesion>(accion),
                ConZonaHorariaAttribute.AUtc(desde),
                ConZonaHorariaAttribute.AUtc(hasta)),
            cancellationToken);
        return Ok(new PaginaResponse<AuditoriaSesionResponse>(
            resultado.Items.Select(MapeoSesiones.Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }
}
