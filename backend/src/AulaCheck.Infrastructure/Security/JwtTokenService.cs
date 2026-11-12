using System.Globalization;
using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Application.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.Infrastructure.Security;

/// <summary>
/// Emite JWT firmados con HMAC-SHA256 (<c>HS256</c>) mediante <see cref="JsonWebTokenHandler"/>.
/// Claims (nombres cortos, ver docs/contrato-api.md): <c>sub</c>, <c>email</c>, <c>name</c>, <c>role</c>, <c>jti</c>,
/// <c>iat</c>, <c>sst</c> (sello de seguridad del usuario) y, cuando aplica, <c>docente_id</c> o <c>estudiante_id</c>.
/// Nunca registra el token ni la clave.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    /// <summary>Nombres de los claims emitidos.</summary>
    public static class Claims
    {
        public const string Sub = "sub";
        public const string Email = "email";
        public const string Name = "name";
        public const string Role = "role";
        public const string Jti = "jti";
        public const string Sst = "sst";
        public const string Exp = "exp";
        public const string Iat = "iat";
        public const string DocenteId = "docente_id";
        public const string EstudianteId = "estudiante_id";
    }

    private readonly IOptions<JwtOptions> _options;
    private readonly TimeProvider _timeProvider;

    // No asigna fechas por su cuenta: se usan las del TimeProvider (comprobable en pruebas).
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    /// <summary>Crea el servicio.</summary>
    public JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _options = options;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public TokenEmitido CrearToken(DatosToken datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var options = _options.Value;

        var claveBytes = JwtOptions.DecodificarClave(options.SigningKey);
        if (claveBytes.Length < JwtOptions.MinSigningKeyBytes)
        {
            throw new InvalidOperationException("La clave de firma JWT no está configurada o es demasiado corta.");
        }

        if (datos.SelloSeguridad == Guid.Empty)
        {
            // Un token sin sello válido nunca superaría la validación de sesión: es un error de programación.
            throw new ArgumentException("El sello de seguridad del usuario es obligatorio para emitir un token.", nameof(datos));
        }

        // Los JWT usan segundos enteros (NumericDate): se trunca para que expiresAtUtc coincida con 'exp'.
        var ahora = DateTime.UnixEpoch.AddSeconds(_timeProvider.GetUtcNow().ToUnixTimeSeconds());
        var expira = ahora.AddMinutes(options.ExpirationMinutes);

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Claims.Sub] = datos.UsuarioId.ToString(CultureInfo.InvariantCulture),
            [Claims.Email] = datos.Email,
            [Claims.Name] = datos.NombreCompleto,
            [Claims.Role] = datos.Rol.ToString(),
            [Claims.Jti] = Guid.NewGuid().ToString("N"),
            [Claims.Sst] = datos.SelloSeguridad.ToString("D", CultureInfo.InvariantCulture),
        };

        if (datos.DocenteId is { } docenteId)
        {
            claims[Claims.DocenteId] = docenteId.ToString(CultureInfo.InvariantCulture);
        }

        if (datos.EstudianteId is { } estudianteId)
        {
            claims[Claims.EstudianteId] = estudianteId.ToString(CultureInfo.InvariantCulture);
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Claims = claims,
            IssuedAt = ahora,   // iat
            NotBefore = ahora,  // nbf
            Expires = expira,   // exp
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(claveBytes), SecurityAlgorithms.HmacSha256),
        };

        var token = _handler.CreateToken(descriptor);
        return new TokenEmitido(token, DateTime.SpecifyKind(expira, DateTimeKind.Utc), options.ExpirationMinutes * 60);
    }
}
