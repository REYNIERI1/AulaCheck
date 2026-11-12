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
/// Matrículas de una asignatura. Lectura: Administrador o Docente dueño de la asignatura (ajena → 404). Escritura:
/// solo Administrador. Las matrículas no se borran: se retiran.
/// </summary>
[ApiController]
[Route("api/asignaturas/{id:int}/matriculas")]
[Authorize]
public sealed class MatriculasController(MatriculasService matriculas) : ControllerBase
{
    /// <summary>Lista las matrículas de la asignatura.</summary>
    /// <param name="id">Id de la asignatura.</param>
    /// <param name="estado">Filtro opcional: <c>Activa</c> o <c>Retirada</c>.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Matrículas, ordenadas por número de cuenta.</response>
    /// <response code="400">Filtro no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador ni Docente.</response>
    /// <response code="404">La asignatura no existe, o es de otro docente.</response>
    [HttpGet]
    [Authorize(Roles = AsignaturasController.RolesLectura)]
    [ProducesResponseType<IReadOnlyList<MatriculaResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<MatriculaResponse>>> Listar(
        int id,
        [FromQuery, RegularExpression(EstadoMatriculaRequest.PatronEstado, ErrorMessage = EstadoMatriculaRequest.MensajeEstadoInvalido)] string? estado = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await matriculas.ListarAsync(id, ParsearEstado(estado), solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? Ok(resultado.Valor!.Select(Mapear).ToList())
            : this.Problema(resultado);
    }

    /// <summary>Matricula a un estudiante, o reactiva su matrícula retirada.</summary>
    /// <response code="200">La matrícula estaba retirada y se reactivó.</response>
    /// <response code="201">Matrícula nueva; la cabecera <c>Location</c> apunta al listado de matrículas de la asignatura.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura o el estudiante no existen.</response>
    /// <response code="409">El estudiante ya tiene una matrícula activa en la asignatura.</response>
    /// <response code="422">La asignatura o el estudiante están inactivos.</response>
    [HttpPost]
    [Authorize(Roles = AsignaturasController.RolEscritura)]
    [ProducesResponseType<MatriculaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<MatriculaResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<MatriculaResponse>> Matricular(int id, [FromBody] MatricularRequest request, CancellationToken cancellationToken)
    {
        var estudianteId = request.EstudianteId!.Value;
        var resultado = await matriculas.MatricularAsync(id, estudianteId, cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var matricula = Mapear(resultado.Valor!);
        return resultado.Tipo == TipoResultado.Creado
            ? Created($"/api/asignaturas/{id}/matriculas", matricula)
            : Ok(matricula);
    }

    /// <summary>Retira o reactiva una matrícula.</summary>
    /// <response code="200">Matrícula con el estado nuevo.</response>
    /// <response code="400">Datos no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    /// <response code="404">La asignatura no existe o el estudiante no está matriculado en ella.</response>
    /// <response code="422">Para reactivarla, la asignatura y el estudiante deben estar activos.</response>
    [HttpPatch("{estudianteId:int}")]
    [Authorize(Roles = AsignaturasController.RolEscritura)]
    [ProducesResponseType<MatriculaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<MatriculaResponse>> CambiarEstado(
        int id,
        int estudianteId,
        [FromBody] EstadoMatriculaRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await matriculas.CambiarEstadoAsync(id, estudianteId, ParsearEstado(request.Estado)!.Value, cancellationToken);
        return resultado.EsCorrecto ? Ok(Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Convierte un estado ya validado con <see cref="EstadoMatriculaRequest.PatronEstado"/>.</summary>
    private static EstadoMatricula? ParsearEstado(string? estado)
        => estado is null ? null : Enum.Parse<EstadoMatricula>(estado, ignoreCase: false);

    private static MatriculaResponse Mapear(MatriculaDetalle m)
        => new(m.AsignaturaId, m.EstudianteId, m.NumeroCuenta, m.NombreCompleto, m.EmailInstitucional, m.Estado, m.FechaMatriculaUtc);
}
