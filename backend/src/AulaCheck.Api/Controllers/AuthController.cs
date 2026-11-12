using System.Globalization;
using AulaCheck.Api.Contracts;
using AulaCheck.Api.Security;
using AulaCheck.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AulaCheck.Api.Controllers;

/// <summary>Inicio y cierre de sesión (JWT) y perfil del usuario autenticado.</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(AuthService authService, SesionService sesionService) : ControllerBase
{
    /// <summary>Inicia sesión con correo y contraseña y devuelve un token de acceso JWT.</summary>
    /// <response code="200">Credenciales válidas: token emitido.</response>
    /// <response code="400">Falta el correo o la contraseña, el correo no es válido o algún campo es demasiado largo.</response>
    /// <response code="401">Credenciales inválidas (mismo mensaje para cualquier causa).</response>
    /// <response code="429">Demasiados intentos (límite por cliente o cuenta bloqueada). Ver la cabecera Retry-After.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(SecurityServiceCollectionExtensions.LoginRateLimitPolicy)]
    [Consumes("application/json")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        // [ApiController] ya devolvió 400 si el modelo no es válido; aquí Email y Password no son nulos.
        var resultado = await authService.LoginAsync(request.Email!, request.Password!, cancellationToken);

        switch (resultado.Estado)
        {
            case EstadoLogin.Exitoso when resultado.Sesion is { } sesion:
                return Ok(new LoginResponse(
                    sesion.Token.AccessToken,
                    "Bearer",
                    sesion.Token.ExpiresAtUtc,
                    sesion.Token.ExpiresInSeconds,
                    new LoginUserResponse(sesion.Usuario.Id, sesion.Usuario.Email, sesion.Usuario.NombreCompleto, sesion.Usuario.Rol)));

            case EstadoLogin.Bloqueado:
                Response.Headers.RetryAfter = (resultado.ReintentarEnSegundos ?? 1).ToString(CultureInfo.InvariantCulture);
                return Problem(
                    detail: ProblemResponses.MensajeDemasiadosIntentos,
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Demasiadas solicitudes");

            default:
                return Problem(
                    detail: ProblemResponses.MensajeCredencialesInvalidas,
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "No autenticado");
        }
    }

    /// <summary>Devuelve el perfil del usuario autenticado (con su perfil de docente o estudiante, si aplica).</summary>
    /// <response code="200">Perfil del usuario.</response>
    /// <response code="401">Sin token, token inválido o expirado, o el usuario ya no existe o está inactivo.</response>
    [HttpGet("me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (User.ObtenerUsuarioId() is not { } usuarioId)
        {
            return Challenge();
        }

        var perfil = await authService.ObtenerUsuarioActualAsync(usuarioId, cancellationToken);
        if (perfil is null)
        {
            return Challenge(); // 401 con ProblemDetails y WWW-Authenticate: Bearer (eventos de JwtBearer).
        }

        return Ok(new MeResponse(
            perfil.Id,
            perfil.Email,
            perfil.NombreCompleto,
            perfil.Rol,
            perfil.Activo,
            perfil.UltimoAccesoUtc,
            perfil.Docente is { } d ? new MeDocenteResponse(d.Id, d.CodigoEmpleado, d.Departamento) : null,
            perfil.Estudiante is { } e ? new MeEstudianteResponse(e.Id, e.NumeroCuenta, e.EmailInstitucional) : null));
    }

    /// <summary>
    /// Cierra la sesión actual: revoca solo este token (su <c>jti</c> se guarda hasta su <c>exp</c>).
    /// Después, cualquier uso del mismo token responde 401.
    /// </summary>
    /// <response code="204">Sesión cerrada.</response>
    /// <response code="401">Sin token, token inválido o expirado, o ya revocado.</response>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (User.ObtenerUsuarioId() is not { } usuarioId
            || User.ObtenerJti() is not { } jti
            || User.ObtenerExpiracionUtc() is not { } expiraUtc)
        {
            return Challenge();
        }

        await sesionService.CerrarSesionAsync(usuarioId, jti, expiraUtc, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Cierra todas las sesiones del usuario: rota su sello de seguridad, así que todos sus tokens dejan de servir,
    /// incluido el actual.
    /// </summary>
    /// <response code="204">Todas las sesiones cerradas.</response>
    /// <response code="401">Sin token, o token inválido, expirado o revocado.</response>
    [HttpPost("logout-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        if (User.ObtenerUsuarioId() is not { } usuarioId
            || !await sesionService.CerrarTodasAsync(usuarioId, cancellationToken))
        {
            return Challenge();
        }

        return NoContent();
    }
}
