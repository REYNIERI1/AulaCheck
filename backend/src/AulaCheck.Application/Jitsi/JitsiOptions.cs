using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Jitsi;

/// <summary>
/// Opciones de la integración real con Jitsi as a Service (sección <c>Jitsi</c>). Los secretos viven solo en el
/// backend (archivo local ignorado por Git): <c>WebhookSecret</c>, <c>WebhookAuthorization</c> y la clave privada.
/// </summary>
public sealed class JitsiOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Jitsi";

    /// <summary>Proveedor guardado en <c>ReunionVirtual.Proveedor</c>.</summary>
    public const string Proveedor = "JitsiJaaS";

    /// <summary>Activa la integración (por defecto, apagada: el simulador sigue siendo la única fuente).</summary>
    public bool Habilitado { get; set; }

    /// <summary>AppID de JaaS (<c>vpaas-magic-cookie-…</c>).</summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>Key ID de la clave de API (<c>AppID/xxxxxx</c>).</summary>
    public string ApiKeyId { get; set; } = string.Empty;

    /// <summary>Ruta del archivo PEM con la clave privada RSA (fuera de Git).</summary>
    public string RutaClavePrivada { get; set; } = string.Empty;

    /// <summary>Signing secret del endpoint de webhook (<c>whsec_…</c>).</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Valor esperado de la cabecera <c>Authorization</c> del webhook.</summary>
    public string WebhookAuthorization { get; set; } = string.Empty;

    /// <summary>Vigencia de cada enlace de ingreso, en minutos.</summary>
    public int VigenciaEnlaceMinutos { get; set; } = 180;

    /// <summary>Tolerancia de la marca de tiempo de la firma del webhook, en segundos.</summary>
    public int ToleranciaFirmaSegundos { get; set; } = 600;
}

/// <summary>Valida <see cref="JitsiOptions"/> al arrancar: si está habilitada, exige toda la configuración.</summary>
public sealed class JitsiOptionsValidator : IValidateOptions<JitsiOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, JitsiOptions o)
    {
        if (!o.Habilitado)
        {
            return ValidateOptionsResult.Success;
        }

        var faltan = new List<string>();
        if (string.IsNullOrWhiteSpace(o.AppId)) faltan.Add("AppId");
        if (string.IsNullOrWhiteSpace(o.ApiKeyId)) faltan.Add("ApiKeyId");
        if (string.IsNullOrWhiteSpace(o.RutaClavePrivada)) faltan.Add("RutaClavePrivada");
        if (string.IsNullOrWhiteSpace(o.WebhookSecret)) faltan.Add("WebhookSecret");
        if (string.IsNullOrWhiteSpace(o.WebhookAuthorization)) faltan.Add("WebhookAuthorization");
        if (faltan.Count > 0)
        {
            return ValidateOptionsResult.Fail($"Jitsi está habilitado pero falta configurar: {string.Join(", ", faltan)}.");
        }

        if (o.VigenciaEnlaceMinutos is < 5 or > 720)
        {
            return ValidateOptionsResult.Fail("Jitsi:VigenciaEnlaceMinutos debe estar entre 5 y 720.");
        }

        return o.ToleranciaFirmaSegundos is < 30 or > 3600
            ? ValidateOptionsResult.Fail("Jitsi:ToleranciaFirmaSegundos debe estar entre 30 y 3600.")
            : ValidateOptionsResult.Success;
    }
}
