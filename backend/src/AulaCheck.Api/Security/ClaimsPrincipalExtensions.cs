using System.Globalization;
using System.Security.Claims;

namespace AulaCheck.Api.Security;

/// <summary>Lectura de los claims del token (nombres cortos, sin mapeo de entrada).</summary>
internal static class ClaimsPrincipalExtensions
{
    /// <summary>Id del usuario (claim <c>sub</c>), o <c>null</c> si falta o no es un entero positivo.</summary>
    public static int? ObtenerUsuarioId(this ClaimsPrincipal user)
    {
        var sub = user.FindFirst("sub")?.Value;
        return int.TryParse(sub, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }
}
