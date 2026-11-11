using AulaCheck.Api.Contracts;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Usuarios del sistema (solo Administrador).</summary>
[ApiController]
[Route("api/usuarios")]
[Authorize(Roles = nameof(RolUsuario.Administrador))]
public sealed class UsuariosController(IConsultasUsuarios consultas) : ControllerBase
{
    /// <summary>Lista los usuarios (sin el hash de la contraseña).</summary>
    /// <response code="200">Lista de usuarios.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Administrador.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UsuarioResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<UsuarioResponse>>> Listar(CancellationToken cancellationToken)
    {
        var usuarios = await consultas.ListarAsync(cancellationToken);
        return Ok(usuarios
            .Select(u => new UsuarioResponse(u.Id, u.Email, u.NombreCompleto, u.Rol, u.Activo, u.UltimoAccesoUtc))
            .ToList());
    }
}
