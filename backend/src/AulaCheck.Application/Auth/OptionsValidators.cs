using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Auth;

/// <summary>
/// Valida <see cref="JwtOptions"/> al arrancar. Los mensajes nunca incluyen el valor de la clave de firma.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errores = new List<string>();

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            errores.Add("Falta 'Jwt:SigningKey'. En desarrollo, genérela con scripts/new-jwt-key.ps1 (appsettings.Development.local.json).");
        }
        else if (JwtOptions.DecodificarClave(options.SigningKey).Length < JwtOptions.MinSigningKeyBytes)
        {
            errores.Add($"'Jwt:SigningKey' debe medir al menos {JwtOptions.MinSigningKeyBytes} bytes (256 bits).");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            errores.Add("Falta 'Jwt:Issuer'.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            errores.Add("Falta 'Jwt:Audience'.");
        }

        if (options.ExpirationMinutes is <= 0 or > 1440)
        {
            errores.Add("'Jwt:ExpirationMinutes' debe estar entre 1 y 1440.");
        }

        if (options.ClockSkewSeconds is < 0 or > 300)
        {
            errores.Add("'Jwt:ClockSkewSeconds' debe estar entre 0 y 300.");
        }

        return errores.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errores);
    }
}

/// <summary>Valida <see cref="AuthOptions"/> al arrancar.</summary>
public sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errores = new List<string>();

        if (options.Lockout is null || options.Lockout.MaxFailedAttempts <= 0)
        {
            errores.Add("'Auth:Lockout:MaxFailedAttempts' debe ser mayor que cero.");
        }

        if (options.Lockout is null || options.Lockout.LockoutMinutes <= 0)
        {
            errores.Add("'Auth:Lockout:LockoutMinutes' debe ser mayor que cero.");
        }

        if (options.RateLimit is null || options.RateLimit.PermitLimit <= 0)
        {
            errores.Add("'Auth:RateLimit:PermitLimit' debe ser mayor que cero.");
        }

        if (options.RateLimit is null || options.RateLimit.WindowSeconds <= 0)
        {
            errores.Add("'Auth:RateLimit:WindowSeconds' debe ser mayor que cero.");
        }

        return errores.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errores);
    }
}
