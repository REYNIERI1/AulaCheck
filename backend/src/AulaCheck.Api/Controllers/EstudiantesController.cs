using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Api.Security;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Estudiantes. <c>GET /api/estudiantes/me/matriculas</c> es del Estudiante autenticado (Fase 3); la gestión de las
/// fichas académicas (rutas con <c>{id:int}</c>, que no chocan con <c>me</c>) es solo del Administrador.
/// </summary>
/// <remarks>
/// El servicio de gestión se inyecta por acción (<see cref="FromServicesAttribute"/>), para que el endpoint del
/// Estudiante no dependa de él.
/// </remarks>
[ApiController]
[Route("api/estudiantes")]
[Authorize]
public sealed class EstudiantesController(IConsultasAcademicas consultas) : ControllerBase
{
    private const string RolAdministrador = nameof(RolUsuario.Administrador);

    /// <summary>Lista las matrículas del estudiante autenticado.</summary>
    /// <response code="200">Matrículas del estudiante (vacía si no tiene ficha de estudiante).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Estudiante.</response>
    [HttpGet("me/matriculas")]
    [Authorize(Roles = nameof(RolUsuario.Estudiante))]
    [ProducesResponseType<IReadOnlyList<MatriculaEstudianteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<MatriculaEstudianteResponse>>> MisMatriculas(CancellationToken cancellationToken)
    {
        if (User.ObtenerUsuarioId() is not { } usuarioId)
        {
            return Challenge();
        }

        var matriculas = await consultas.ListarMatriculasDelEstudianteAsync(usuarioId, cancellationToken);
        return Ok(matriculas
            .Select(m => new MatriculaEstudianteResponse(m.AsignaturaId, m.Codigo, m.Nombre, m.Seccion, m.Periodo, m.Estado))
            .ToList());
    }

    /// <summary>Lista las fichas de estudiantes (paginado).</summary>
    /// <param name="estudiantes">Servicio de gestión de estudiantes.</param>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="buscar">Texto que se busca en el número de cuenta, el nombre o el correo institucional.</param>
    /// <param name="activo">Estado.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de estudiantes.</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    [HttpGet]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType<PaginaResponse<EstudianteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<EstudianteResponse>>> Listar(
        [FromServices] EstudiantesService estudiantes,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        [FromQuery, MaxLength(Paginacion.BuscarMaxLength, ErrorMessage = "El texto de búsqueda no puede superar 100 caracteres.")] string? buscar = null,
        [FromQuery] bool? activo = null,
        CancellationToken cancellationToken = default)
    {
        var resultado = await estudiantes.ListarAsync(new ConsultaEstudiantes(pagina, tamano, buscar, activo), cancellationToken);
        return Ok(new PaginaResponse<EstudianteResponse>(
            resultado.Items.Select(Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }

    /// <summary>Obtiene la ficha de un estudiante.</summary>
    /// <response code="200">El estudiante.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">El estudiante no existe.</response>
    [HttpGet("{id:int}", Name = nameof(ObtenerEstudiante))]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType<EstudianteResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<EstudianteResponse>> ObtenerEstudiante(
        int id,
        [FromServices] EstudiantesService estudiantes,
        CancellationToken cancellationToken)
    {
        var resultado = await estudiantes.ObtenerAsync(id, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Crea la ficha de un estudiante (activa y sin usuario vinculado).</summary>
    /// <response code="201">Estudiante creado; la cabecera <c>Location</c> apunta a él.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="409">El número de cuenta o el correo institucional ya existen.</response>
    [HttpPost]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType<EstudianteResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<EstudianteResponse>> Crear(
        [FromBody] EstudianteRequest request,
        [FromServices] EstudiantesService estudiantes,
        CancellationToken cancellationToken)
    {
        var resultado = await estudiantes.CrearAsync(Datos(request), cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var creado = Mapear(resultado.Valor!);
        return CreatedAtRoute(nameof(ObtenerEstudiante), new { id = creado.Id }, creado);
    }

    /// <summary>Actualiza los datos de la ficha (no cambia el estado ni el usuario vinculado).</summary>
    /// <response code="200">Estudiante actualizado.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">El estudiante no existe.</response>
    /// <response code="409">El número de cuenta o el correo institucional pertenecen a otro estudiante.</response>
    [HttpPut("{id:int}")]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType<EstudianteResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<EstudianteResponse>> Actualizar(
        int id,
        [FromBody] EstudianteRequest request,
        [FromServices] EstudiantesService estudiantes,
        CancellationToken cancellationToken)
    {
        var resultado = await estudiantes.ActualizarAsync(id, Datos(request), cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Activa o desactiva al estudiante. Si tiene usuario vinculado, también lo activa o desactiva (sus tokens dejan
    /// de servir de inmediato al desactivarlo).
    /// </summary>
    /// <response code="200">Estudiante con el estado nuevo.</response>
    /// <response code="400">Cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">El estudiante no existe.</response>
    [HttpPatch("{id:int}/estado")]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType<EstudianteResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<EstudianteResponse>> CambiarEstado(
        int id,
        [FromBody] EstadoEstudianteRequest request,
        [FromServices] EstudiantesService estudiantes,
        CancellationToken cancellationToken)
    {
        var resultado = await estudiantes.CambiarEstadoAsync(id, request.Activo!.Value, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Borra físicamente la ficha de un estudiante sin dependencias.</summary>
    /// <response code="204">Estudiante borrado.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">El estudiante no existe.</response>
    /// <response code="409">Tiene dependencias (matrículas, participaciones, asistencias, etc.): se sugiere desactivarlo.</response>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = RolAdministrador)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Eliminar(
        int id,
        [FromServices] EstudiantesService estudiantes,
        CancellationToken cancellationToken)
    {
        var resultado = await estudiantes.EliminarAsync(id, cancellationToken);
        return resultado.EsCorrecto ? NoContent() : this.Problema(resultado);
    }

    private static DatosEstudiante Datos(EstudianteRequest request)
        => new(request.NumeroCuenta!, request.NombreCompleto!, request.EmailInstitucional!);

    private static EstudianteResponse Mapear(EstudianteDetalle e)
        => new(e.Id, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, e.Activo, e.UsuarioId);
}
