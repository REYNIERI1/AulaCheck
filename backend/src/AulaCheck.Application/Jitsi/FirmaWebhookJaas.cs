using System.Security.Cryptography;
using System.Text;

namespace AulaCheck.Application.Jitsi;

/// <summary>
/// Autenticidad de los webhooks de JaaS. Cabecera <c>X-Jaas-Signature: t=&lt;unix&gt;,v1=&lt;base64&gt;</c>; la firma es
/// HMAC-SHA256 (base64) de <c>"{t}.{cuerpo}"</c> con el signing secret del endpoint. Solo vale el esquema <c>v1</c>.
/// Además se compara la cabecera <c>Authorization</c> en tiempo constante.
/// </summary>
public static class FirmaWebhookJaas
{
    /// <summary>Calcula la cabecera de firma (útil para las pruebas).</summary>
    public static string Firmar(byte[] cuerpo, string secreto, long marcaUnix)
    {
        var t = marcaUnix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"t={t},v1={Calcular(cuerpo, secreto, t)}";
    }

    /// <summary>Verifica firma y marca de tiempo (rechaza repeticiones antiguas o futuras fuera de la tolerancia).</summary>
    public static bool FirmaValida(string? cabecera, byte[] cuerpo, string secreto, DateTimeOffset ahora, int toleranciaSegundos)
    {
        if (string.IsNullOrWhiteSpace(cabecera) || string.IsNullOrEmpty(secreto))
        {
            return false;
        }

        string? t = null;
        var v1 = new List<string>();
        foreach (var parte in cabecera.Split(','))
        {
            var kv = parte.Split('=', 2);
            if (kv.Length != 2)
            {
                continue;
            }

            switch (kv[0].Trim())
            {
                case "t":
                    t = kv[1].Trim();
                    break;
                case "v1":
                    v1.Add(kv[1].Trim());
                    break;
            }
        }

        if (t is null || v1.Count == 0 || !long.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ts))
        {
            return false;
        }

        if (Math.Abs(ahora.ToUnixTimeSeconds() - ts) > toleranciaSegundos)
        {
            return false;
        }

        var esperada = Encoding.UTF8.GetBytes(Calcular(cuerpo, secreto, t));
        var valida = false;
        foreach (var f in v1)
        {
            valida |= CryptographicOperations.FixedTimeEquals(esperada, Encoding.UTF8.GetBytes(f));
        }

        return valida;
    }

    /// <summary>Compara la cabecera <c>Authorization</c> con la esperada, en tiempo constante.</summary>
    public static bool AutorizacionValida(string? recibida, string esperada)
        => !string.IsNullOrEmpty(esperada)
           && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recibida ?? string.Empty), Encoding.UTF8.GetBytes(esperada));

    private static string Calcular(byte[] cuerpo, string secreto, string t)
    {
        var firmado = new byte[Encoding.UTF8.GetByteCount(t) + 1 + cuerpo.Length];
        var n = Encoding.UTF8.GetBytes(t, firmado);
        firmado[n] = (byte)'.';
        Buffer.BlockCopy(cuerpo, 0, firmado, n + 1, cuerpo.Length);
        return Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), firmado));
    }
}
