using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>
/// Clave JWT de PRUEBA (no es la de desarrollo: esa vive en appsettings.Development.local.json y no se lee aquí)
/// y utilidades para fabricar tokens válidos e inválidos.
/// </summary>
public static class TokensDePrueba
{
    public const string Issuer = "AulaCheck.Api";
    public const string Audience = "AulaCheck.Clients";

    /// <summary>64 bytes deterministas (sirven también para firmar con HS512 en la prueba de "otro algoritmo").</summary>
    public static readonly byte[] ClaveBytes = Enumerable.Range(0, 64).Select(i => (byte)((i * 37) + 11)).ToArray();

    /// <summary>Clave en Base64, tal como se inyecta en <c>Jwt:SigningKey</c>.</summary>
    public static readonly string ClaveBase64 = Convert.ToBase64String(ClaveBytes);

    /// <summary>
    /// Crea un JWT con los parámetros indicados (por defecto, válido para la API de pruebas).
    /// Fase 4: incluye el claim <c>sst</c>. Por defecto es el sello inicial determinista del usuario falso
    /// (<see cref="DatosFalsos.SelloInicial"/>); <paramref name="sst"/> lo sustituye (texto libre, para probar valores
    /// inválidos) y <paramref name="sinSst"/> lo omite (token anterior a la Fase 4). <paramref name="jti"/> fija el jti.
    /// </summary>
    public static string Crear(
        string rol,
        int sub,
        DateTime? ahoraUtc = null,
        TimeSpan? expiraEn = null,
        DateTime? nbf = null,
        string issuer = Issuer,
        string audience = Audience,
        byte[]? clave = null,
        string algoritmo = SecurityAlgorithms.HmacSha256,
        bool sinExp = false,
        string? sst = null,
        bool sinSst = false,
        string? jti = null,
        bool sinJti = false)
    {
        var ahora = ahoraUtc ?? DateTime.UtcNow;
        var claims = new Dictionary<string, object>
        {
            ["sub"] = sub.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["email"] = $"qa{sub}@qa.aulacheck.test",
            ["name"] = "[QA] Token de prueba",
            ["role"] = rol,
        };
        if (!sinJti)
        {
            claims["jti"] = jti ?? Guid.NewGuid().ToString("N");
        }

        if (!sinSst)
        {
            claims["sst"] = sst ?? DatosFalsos.SelloInicial(sub).ToString("D");
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = ahora,
            NotBefore = nbf ?? ahora,
            Expires = sinExp ? null : ahora.Add(expiraEn ?? TimeSpan.FromMinutes(60)),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(clave ?? ClaveBytes), algoritmo),
        };

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    /// <summary>Token válido (firmado con la clave de prueba) con un <c>sub</c> arbitrario (texto).</summary>
    public static string CrearConSub(string sub, string rol)
    {
        var ahora = DateTime.UtcNow;
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = new Dictionary<string, object> { ["sub"] = sub, ["role"] = rol },
            IssuedAt = ahora,
            NotBefore = ahora,
            Expires = ahora.AddMinutes(10),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(ClaveBytes), SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>Token sin firma (<c>alg: none</c>) con el payload indicado.</summary>
    public static string SinFirma(string rol, int sub)
    {
        var ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64UrlEncoder.Encode(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["sub"] = sub.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["role"] = rol,
            ["iss"] = Issuer,
            ["aud"] = Audience,
            ["iat"] = ahora,
            ["nbf"] = ahora,
            ["exp"] = ahora + 3600,
        }));
        return header + "." + payload + ".";
    }

    /// <summary>Reemplaza el payload (p. ej. cambia el rol) conservando la cabecera y la firma originales.</summary>
    public static string ManipularPayload(string token, Func<string, string> cambio)
    {
        var partes = token.Split('.');
        var json = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(partes[1]));
        var nuevo = cambio(json);
        if (nuevo == json)
        {
            throw new InvalidOperationException("La manipulación no cambió el payload.");
        }

        return partes[0] + "." + Base64UrlEncoder.Encode(nuevo) + "." + partes[2];
    }

    /// <summary>Altera un carácter en medio de la firma (no el último, que puede contener solo bits de relleno).</summary>
    public static string ManipularFirma(string token)
    {
        var partes = token.Split('.');
        var firma = partes[2].ToCharArray();
        var i = firma.Length / 2;
        firma[i] = firma[i] == 'A' ? 'B' : 'A';
        return partes[0] + "." + partes[1] + "." + new string(firma);
    }

    /// <summary>Lee el payload de un token (sin validar) como JSON.</summary>
    public static JsonElement LeerPayload(string token)
    {
        var json = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(token.Split('.')[1]));
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    /// <summary>Lee la cabecera de un token (sin validar) como JSON.</summary>
    public static JsonElement LeerCabecera(string token)
    {
        var json = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(token.Split('.')[0]));
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
