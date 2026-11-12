using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Asignaturas. Lectura: Administrador (todas) o Docente (solo las suyas; una ajena responde 404). Escritura: solo
/// Administrador.
/// </summary>
[ApiController]
[Route("api/asignaturas")]
[Authorize]
public sealed class AsignaturasController(AsignaturasService asignaturas) : ControllerBase
{
    /// <summary>Roles que pueden leer asignaturas y matrículas.</summary>
    internal const string RolesLectura = nameof(RolUsuario.Administrador) + "," + nameof(RolUsuario.Docente);

    /// <summary>Rol de las escrituras.</summary>
    internal const string RolEscritura = nameof(RolUsuario.Administrador);

    /// <summary>Lista las asignaturas (paginado).</summary>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="buscar">Texto que se busca en el código o el nombre.</param>
    /// <param name="periodo">Periodo exacto.</param>
    /// <param name="activa">Estado.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de asignaturas (para un Docente, solo las suyas).</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador ni Docente.</response>
    [HttpGet]
    [Authorize(Roles = RolesLectura)]
    [ProducesResponseType<PaginaResponse<AsignaturaResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<AsignaturaResponse>>> Listar(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        [FromQuery, MaxLength(Paginacion.BuscarMaxLength, ErrorMessage = "El texto de búsqueda no puede superar 100 caracteres.")] string? buscar = null,
        [FromQuery, MaxLength(20, ErrorMessage = "El periodo no puede superar 20 caracteres.")] string? periodo = null,
        [FromQuery] bool? activa = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asignaturas.ListarAsync(
            new ConsultaAsignaturas(pagina, tamano, buscar, periodo, activa),
            solicitante,
            cancellationToken);
        return Ok(new PaginaResponse<AsignaturaResponse>(
            resultado.Items.Select(Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }

    /// <summary>Obtiene una asignatura.</summary>
    /// <response code="200">La asignatura.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador ni Docente.</response>
    /// <response code="404">No existe, o es de otro docente.</response>
    [HttpGet("{id:int}", Name = nameof(ObtenerAsignatura))]
    [Authorize(Roles = RolesLectura)]
    [ProducesResponseType<AsignaturaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AsignaturaResponse>> ObtenerAsignatura(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asignaturas.ObtenerAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Crea una asignatura (activa).</summary>
    /// <response code="201">Asignatura creada; la cabecera <c>Location</c> apunta a ella.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="409">Ya existe una asignatura con el mismo código, sección y periodo.</response>
    /// <response code="422">El docente no existe.</response>
    [HttpPost]
    [Authorize(Roles = RolEscritura)]
    [ProducesResponseType<AsignaturaResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<AsignaturaResponse>> Crear([FromBody] AsignaturaRequest request, CancellationToken cancellationToken)
    {
        var resultado = await asignaturas.CrearAsync(Datos(request), cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var creada = Mapear(resultado.Valor!);
        return CreatedAtRoute(nameof(ObtenerAsignatura), new { id = creada.Id }, creada);
    }

    /// <summary>Actualiza los datos de una asignatura (no cambia su estado).</summary>
    /// <response code="200">Asignatura actualizada.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura no existe.</response>
    /// <response code="409">Ya existe otra asignatura con el mismo código, sección y periodo.</response>
    /// <response code="422">El docente no existe.</response>
    [HttpPut("{id:int}")]
    [Authorize(Roles = RolEscritura)]
    [ProducesResponseType<AsignaturaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<AsignaturaResponse>> Actualizar(int id, [FromBody] AsignaturaRequest request, CancellationToken cancellationToken)
    {
        var resultado = await asignaturas.ActualizarAsync(id, Datos(request), cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Activa o desactiva una asignatura.</summary>
    /// <response code="200">Asignatura con el estado nuevo.</response>
    /// <response code="400">Cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura no existe.</response>
    [HttpPatch("{id:int}/estado")]
    [Authorize(Roles = RolEscritura)]
    [ProducesResponseType<AsignaturaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AsignaturaResponse>> CambiarEstado(int id, [FromBody] EstadoAsignaturaRequest request, CancellationToken cancellationToken)
    {
        var resultado = await asignaturas.CambiarEstadoAsync(id, request.Activa!.Value, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Borra físicamente una asignatura sin matrículas, sesiones ni vínculos externos.</summary>
    /// <response code="204">Asignatura borrada.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura no existe.</response>
    /// <response code="409">Tiene dependencias: se sugiere desactivarla.</response>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = RolEscritura)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken cancellationToken)
    {
        var resultado = await asignaturas.EliminarAsync(id, cancellationToken);
        return resultado.EsCorrecto ? NoContent() : this.Problema(resultado);
    }

    private static DatosAsignatura Datos(AsignaturaRequest request)
        => new(request.Codigo!, request.Nombre!, request.Seccion!, request.Periodo!, request.DocenteId!.Value);

    private static AsignaturaResponse Mapear(AsignaturaDetalle a)
        => new(
            a.Id,
            a.Codigo,
            a.Nombre,
            a.Seccion,
            a.Periodo,
            a.Activa,
            new DocenteResumenResponse(a.Docente.Id, a.Docente.NombreCompleto, a.Docente.CodigoEmpleado),
            a.EstudiantesMatriculados,
            a.ToleranciaMinutosPredeterminada,
            a.PorcentajeMinimoPredeterminado);
}
