using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Security;

/// <summary>Emite los tokens de acceso (JWT) de AulaCheck.</summary>
public interface IJwtTokenService
{
    /// <summary>Crea un token firmado para el usuario indicado.</summary>
    /// <param name="datos">Datos del usuario que se incluyen como claims.</param>
    /// <returns>El token y su expiración.</returns>
    TokenEmitido CrearToken(DatosToken datos);
}

/// <summary>Datos del usuario con los que se construyen los claims del token.</summary>
/// <param name="UsuarioId">Claim <c>sub</c>.</param>
/// <param name="Email">Claim <c>email</c>.</param>
/// <param name="NombreCompleto">Claim <c>name</c>.</param>
/// <param name="Rol">Claim <c>role</c>.</param>
/// <param name="DocenteId">Claim <c>docente_id</c> (solo si el usuario es docente).</param>
/// <param name="EstudianteId">Claim <c>estudiante_id</c> (solo si el usuario es estudiante y tiene ficha).</param>
public sealed record DatosToken(
    int UsuarioId,
    string Email,
    string NombreCompleto,
    RolUsuario Rol,
    int? DocenteId,
    int? EstudianteId)
{
    /// <summary>
    /// Claim <c>sst</c>: sello de seguridad actual del usuario. Es obligatorio; el emisor rechaza
    /// <see cref="Guid.Empty"/> para no emitir tokens que nunca superarían la validación de sesión.
    /// </summary>
    public Guid SelloSeguridad { get; init; }
}

/// <summary>Token de acceso emitido.</summary>
/// <param name="AccessToken">JWT compacto (no se debe registrar en logs).</param>
/// <param name="ExpiresAtUtc">Expiración en UTC.</param>
/// <param name="ExpiresInSeconds">Segundos de validez desde la emisión.</param>
public sealed record TokenEmitido(string AccessToken, DateTime ExpiresAtUtc, int ExpiresInSeconds)
{
    /// <summary>Representación segura para logs: nunca incluye el token.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("AccessToken = ***, ExpiresAtUtc = ")
            .Append(ExpiresAtUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .Append(", ExpiresInSeconds = ")
            .Append(ExpiresInSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}
