using AulaCheck.Api.Contracts;
using AulaCheck.Api.Security;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Docentes. <c>GET /api/docentes/me/asignaturas</c> es del Docente autenticado (Fase 3); <c>GET /api/docentes</c>
/// (solo lectura, para asignar asignaturas) es del Administrador.
/// </summary>
[ApiController]
[Route("api/docentes")]
[Authorize]
public sealed class DocentesController(IConsultasAcademicas consultas) : ControllerBase
{
    /// <summary>Lista los docentes con los datos públicos de su usuario.</summary>
    /// <param name="docentes">Consultas de docentes (inyectadas por acción).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Docentes, ordenados por nombre.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    [HttpGet]
    [Authorize(Roles = nameof(RolUsuario.Administrador))]
    [ProducesResponseType<IReadOnlyList<DocenteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<DocenteResponse>>> Listar(
        [FromServices] IConsultasDocentes docentes,
        CancellationToken cancellationToken)
    {
        var lista = await docentes.ListarAsync(cancellationToken);
        return Ok(lista
            .Select(d => new DocenteResponse(d.Id, d.UsuarioId, d.CodigoEmpleado, d.NombreCompleto, d.Email, d.Departamento))
            .ToList());
    }

    /// <summary>Lista las asignaturas que imparte el docente autenticado.</summary>
    /// <response code="200">Asignaturas del docente (vacía si no tiene perfil de docente).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Docente.</response>
    [HttpGet("me/asignaturas")]
    [Authorize(Roles = nameof(RolUsuario.Docente))]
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
