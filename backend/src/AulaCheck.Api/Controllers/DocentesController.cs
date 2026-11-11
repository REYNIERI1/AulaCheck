using AulaCheck.Api.Contracts;
using AulaCheck.Api.Security;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Recursos del docente autenticado (solo Docente).</summary>
[ApiController]
[Route("api/docentes")]
[Authorize(Roles = nameof(RolUsuario.Docente))]
public sealed class DocentesController(IConsultasAcademicas consultas) : ControllerBase
{
    /// <summary>Lista las asignaturas que imparte el docente autenticado.</summary>
    /// <response code="200">Asignaturas del docente (vacía si no tiene perfil de docente).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Docente.</response>
    [HttpGet("me/asignaturas")]
    [ProducesResponseType<IReadOnlyList<AsignaturaDocenteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AsignaturaDocenteResponse>>> MisAsignaturas(CancellationToken cancellationToken)
    {
        if (User.ObtenerUsuarioId() is not { } usuarioId)
        {
            return Challenge();
        }

        var asignaturas = await consultas.ListarAsignaturasDelDocenteAsync(usuarioId, cancellationToken);
        return Ok(asignaturas
            .Select(a => new AsignaturaDocenteResponse(a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.EstudiantesMatriculados))
            .ToList());
    }
}
