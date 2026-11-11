using System.Text;

namespace AulaCheck.Application.Auth;

/// <summary>Configuración de los tokens JWT (sección <c>Jwt</c>).</summary>
public sealed class JwtOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Jwt";

    /// <summary>Longitud mínima de la clave de firma, en bytes (256 bits para HS256).</summary>
    public const int MinSigningKeyBytes = 32;

    /// <summary>Emisor (<c>iss</c>).</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Audiencia (<c>aud</c>).</summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>
    /// Clave de firma HS256. Nunca se versiona: en desarrollo vive en <c>appsettings.Development.local.json</c>.
    /// Se interpreta como Base64; si no es Base64 válido, se usan sus bytes UTF-8.
    /// </summary>
    public string? SigningKey { get; set; }

    /// <summary>Minutos de validez del token.</summary>
    public int ExpirationMinutes { get; set; } = 60;

    /// <summary>Tolerancia de reloj, en segundos, al validar <c>exp</c> y <c>nbf</c>.</summary>
    public int ClockSkewSeconds { get; set; } = 30;

    /// <summary>
    /// Decodifica una clave de firma: Base64 si es válida; si no, sus bytes UTF-8.
    /// Devuelve un arreglo vacío si la clave es nula o vacía.
    /// </summary>
    public static byte[] DecodificarClave(string? signingKey)
    {
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            return [];
        }

        var key = signingKey.Trim();
        var buffer = new byte[(key.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(key, buffer, out var written)
            ? buffer[..written]
            : Encoding.UTF8.GetBytes(key);
    }
}
