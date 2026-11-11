using AulaCheck.Api.Contracts;
using AulaCheck.Api.Security;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Recursos del estudiante autenticado (solo Estudiante).</summary>
[ApiController]
[Route("api/estudiantes")]
[Authorize(Roles = nameof(RolUsuario.Estudiante))]
public sealed class EstudiantesController(IConsultasAcademicas consultas) : ControllerBase
{
    /// <summary>Lista las matrículas del estudiante autenticado.</summary>
    /// <response code="200">Matrículas del estudiante (vacía si no tiene ficha de estudiante).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Estudiante.</response>
    [HttpGet("me/matriculas")]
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
}
