using System.Globalization;
using System.Security.Claims;
using AulaCheck.Infrastructure.Security;

namespace AulaCheck.Api.Security;

/// <summary>Lectura de los claims del token (nombres cortos, sin mapeo de entrada).</summary>
internal static class ClaimsPrincipalExtensions
{
    /// <summary>Id del usuario (claim <c>sub</c>), o <c>null</c> si falta o no es un entero positivo.</summary>
    public static int? ObtenerUsuarioId(this ClaimsPrincipal user)
    {
        var sub = user.FindFirst(JwtTokenService.Claims.Sub)?.Value;
        return int.TryParse(sub, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }

    /// <summary>Sello de seguridad (claim <c>sst</c>) en texto, o <c>null</c> si falta.</summary>
    public static string? ObtenerSelloSeguridad(this ClaimsPrincipal user)
        => user.FindFirst(JwtTokenService.Claims.Sst)?.Value;

    /// <summary>Identificador del token (claim <c>jti</c>), o <c>null</c> si falta o está vacío.</summary>
    public static string? ObtenerJti(this ClaimsPrincipal user)
        => user.FindFirst(JwtTokenService.Claims.Jti)?.Value is { Length: > 0 } jti ? jti : null;

    /// <summary>Expiración del token (claim <c>exp</c>, segundos Unix) en UTC, o <c>null</c> si falta o no es válida.</summary>
    public static DateTime? ObtenerExpiracionUtc(this ClaimsPrincipal user)
    {
        var exp = user.FindFirst(JwtTokenService.Claims.Exp)?.Value;
        if (!long.TryParse(exp, NumberStyles.None, CultureInfo.InvariantCulture, out var segundos))
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(segundos).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
