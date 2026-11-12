using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Application.Common;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Sincronización académica con Canvas (Fase 5), solo para el Administrador. Hoy la fuente es un SIMULADOR
/// (<c>CanvasSimulator</c>): no existe ninguna conexión real con Canvas.
/// </summary>
/// <remarks>
/// Los servicios se inyectan por acción: los GET de la bitácora no dependen del proveedor.
/// </remarks>
[ApiController]
[Route("api/integraciones/canvas/sincronizaciones")]
[Authorize(Roles = nameof(RolUsuario.Administrador))]
public sealed class IntegracionesCanvasController : ControllerBase
{
    /// <summary>
    /// Ejecuta una sincronización del periodo. Queda registrada en la bitácora aunque falle.
    /// </summary>
    /// <response code="201">Ejecución registrada (resultado <c>Exitosa</c> o <c>Fallida</c>); <c>Location</c> apunta a ella.</response>
    /// <response code="400">Cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="409">Ya hay otra sincronización en curso (esta queda registrada como <c>Fallida</c>).</response>
    [HttpPost]
    [ProducesResponseType<SincronizacionResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SincronizacionResponse>> Sincronizar(
        [FromBody] SincronizacionRequest request,
        [FromServices] SincronizacionCanvasService sincronizacion,
        CancellationToken cancellationToken)
    {
        var resultado = await sincronizacion.SincronizarAsync(request.Periodo, cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var creada = Mapear(resultado.Valor!);
        return CreatedAtRoute(nameof(ObtenerSincronizacion), new { id = creada.Id }, creada);
    }

    /// <summary>Lista las sincronizaciones (paginado), de la más reciente a la más antigua.</summary>
    /// <param name="consulta">Servicio de consulta de la bitácora.</param>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de sincronizaciones.</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    [HttpGet]
    [ProducesResponseType<PaginaResponse<SincronizacionResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<SincronizacionResponse>>> Listar(
        [FromServices] ConsultaSincronizacionesService consulta,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        CancellationToken cancellationToken = default)
    {
        var resultado = await consulta.ListarAsync(pagina, tamano, cancellationToken);
        return Ok(new PaginaResponse<SincronizacionResponse>(
            resultado.Items.Select(Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }

    /// <summary>Obtiene una sincronización.</summary>
    /// <response code="200">La sincronización.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La sincronización no existe.</response>
    [HttpGet("{id:int}", Name = nameof(ObtenerSincronizacion))]
    [ProducesResponseType<SincronizacionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<SincronizacionResponse>> ObtenerSincronizacion(
        int id,
        [FromServices] ConsultaSincronizacionesService consulta,
        CancellationToken cancellationToken)
    {
        var resultado = await consulta.ObtenerAsync(id, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    private static SincronizacionResponse Mapear(SincronizacionDetalle s)
        => new(
            s.Id,
            s.Proveedor,
            s.Tipo,
            s.Periodo,
            s.InicioUtc,
            s.FinUtc,
            s.Resultado.ToString(),
            new ResumenSincronizacionResponse(
                Contadores(s.Resumen.Cursos),
                Contadores(s.Resumen.Estudiantes),
                new ContadoresMatriculasResponse(
                    s.Resumen.Matriculas.Creadas,
                    s.Resumen.Matriculas.Reactivadas,
                    s.Resumen.Matriculas.Retiradas,
                    s.Resumen.Matriculas.SinCambios,
                    s.Resumen.Matriculas.Omitidas)),
            s.Errores.Select(Incidencia).ToList(),
            s.Advertencias.Select(Incidencia).ToList());

    private static ContadoresEntidadResponse Contadores(ContadoresEntidad c)
        => new(c.Creados, c.Vinculados, c.SinCambios, c.Omitidos);

    private static IncidenciaSincronizacionResponse Incidencia(IncidenciaSincronizacion i)
        => new(i.Codigo, i.Entidad, i.IdExterno, i.Detalle);
}
