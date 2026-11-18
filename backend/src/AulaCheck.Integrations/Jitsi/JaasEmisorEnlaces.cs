using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Jitsi;

namespace AulaCheck.Integrations.Jitsi;

/// <summary>
/// Emite enlaces de ingreso a Jitsi as a Service (<c>https://8x8.vc/{AppID}/{sala}?jwt=…</c>). El JWT (RS256) se firma
/// en el servidor con la clave privada local; nunca viaja la clave. La identidad (<c>id</c>, nombre y correo
/// institucional) permite que los webhooks identifiquen al estudiante. Es una integración REAL; el simulador de Zoom
/// sigue disponible por separado.
/// </summary>
public sealed class JaasEmisorEnlaces : IEmisorEnlacesReunion, IDisposable
{
    private readonly JitsiOptions _opciones;
    private readonly TimeProvider _tiempo;
    private readonly RSA? _rsa;

    /// <summary>Crea el emisor; si la integración está habilitada, carga la clave privada (falla al arrancar si no existe).</summary>
    public JaasEmisorEnlaces(JitsiOptions opciones, TimeProvider tiempo)
    {
        _opciones = opciones;
        _tiempo = tiempo;
        if (opciones.Habilitado)
        {
            _rsa = RSA.Create();
            _rsa.ImportFromPem(File.ReadAllText(opciones.RutaClavePrivada));
        }
    }

    /// <inheritdoc />
    public string Proveedor => JitsiOptions.Proveedor;

    /// <inheritdoc />
    public bool Habilitado => _opciones.Habilitado && _rsa is not null;

    /// <inheritdoc />
    public string CrearEnlace(string sala, IdentidadReunion identidad, bool moderador)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        if (!Habilitado)
        {
            throw new InvalidOperationException("La integración con Jitsi no está habilitada.");
        }

        return $"https://8x8.vc/{_opciones.AppId}/{sala}?jwt={CrearJwt(sala, identidad, moderador)}";
    }

    /// <summary>JWT RS256 de JaaS (aud=jitsi, iss=chat, sub=AppID, room, context.user).</summary>
    internal string CrearJwt(string sala, IdentidadReunion identidad, bool moderador)
    {
        var ahora = _tiempo.GetUtcNow();
        var cabecera = new JsonObject { ["alg"] = "RS256", ["kid"] = _opciones.ApiKeyId, ["typ"] = "JWT" };
        var carga = new JsonObject
        {
            ["aud"] = "jitsi",
            ["iss"] = "chat",
            ["iat"] = ahora.ToUnixTimeSeconds(),
            ["nbf"] = ahora.AddMinutes(-5).ToUnixTimeSeconds(),
            ["exp"] = ahora.AddMinutes(_opciones.VigenciaEnlaceMinutos).ToUnixTimeSeconds(),
            ["sub"] = _opciones.AppId,
            ["room"] = sala,
            ["context"] = new JsonObject
            {
                ["user"] = new JsonObject
                {
                    ["id"] = identidad.Id,
                    ["name"] = identidad.Nombre,
                    ["email"] = identidad.Email,
                    ["moderator"] = moderador ? "true" : "false",
                },
                ["features"] = new JsonObject
                {
                    ["recording"] = "false",
                    ["livestreaming"] = "false",
                    ["transcription"] = "false",
                    ["outbound-call"] = "false",
                },
            },
        };

        var firmando = Base64Url(Encoding.UTF8.GetBytes(cabecera.ToJsonString())) + "." + Base64Url(Encoding.UTF8.GetBytes(carga.ToJsonString()));
        var firma = _rsa!.SignData(Encoding.ASCII.GetBytes(firmando), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return firmando + "." + Base64Url(firma);
    }

    /// <inheritdoc />
    public void Dispose() => _rsa?.Dispose();

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
