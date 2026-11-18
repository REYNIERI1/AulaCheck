using System.Net;

namespace AulaCheck.Api.Security;

/// <summary>
/// Detrás de Cloudflare Tunnel (cloudflared) toda conexión llega desde loopback. Si
/// <c>Proxy:ConfiarEnCabeceraCloudflare</c> está activo, la conexión directa es loopback y existe una cabecera
/// <c>CF-Connecting-IP</c> con una IP válida, sustituye <c>Connection.RemoteIpAddress</c> por esa IP para que el
/// límite de intentos particione por cliente real. En cualquier otro caso no hace nada.
/// </summary>
internal sealed class IpClienteCloudflareMiddleware(RequestDelegate next, bool confiar)
{
    /// <summary>Clave de configuración (booleana; por defecto false).</summary>
    public const string ClaveConfiguracion = "Proxy:ConfiarEnCabeceraCloudflare";

    /// <summary>Nombre de la cabecera con la IP del cliente.</summary>
    public const string Cabecera = "CF-Connecting-IP";

    public Task InvokeAsync(HttpContext context)
    {
        if (confiar
            && context.Connection.RemoteIpAddress is { } directa
            && IPAddress.IsLoopback(directa)
            && context.Request.Headers.TryGetValue(Cabecera, out var valores)
            && valores.Count == 1
            && TryParseIp(valores[0], out var real))
        {
            context.Connection.RemoteIpAddress = real;
        }

        return next(context);
    }

    private static bool TryParseIp(string? texto, out IPAddress ip)
    {
        ip = IPAddress.None;
        texto = texto?.Trim();
        // Exige notación de IP (puntos o dos puntos); .NET acepta "1" como 0.0.0.1.
        if (string.IsNullOrEmpty(texto) || texto.Length > 45 || texto.AsSpan().IndexOfAny('.', ':') < 0
            || !IPAddress.TryParse(texto, out var parsed))
        {
            return false;
        }

        ip = parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4() : parsed;
        return true;
    }
}

/// <summary>Registro del middleware de IP real detrás de Cloudflare.</summary>
internal static class IpClienteCloudflareExtensions
{
    /// <summary>Agrega el middleware según la configuración (llamar antes de <c>UseRateLimiter</c>).</summary>
    public static IApplicationBuilder UseIpClienteCloudflare(this IApplicationBuilder app, IConfiguration configuration)
    {
        var confiar = configuration.GetValue<bool>(IpClienteCloudflareMiddleware.ClaveConfiguracion);
        return app.UseMiddleware<IpClienteCloudflareMiddleware>(confiar);
    }
}
