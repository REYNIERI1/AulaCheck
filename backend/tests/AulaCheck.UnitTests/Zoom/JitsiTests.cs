using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Jitsi;
using AulaCheck.Integrations.Jitsi;

namespace AulaCheck.UnitTests.Zoom;

/// <summary>Integración real con Jitsi (JaaS): firma de webhooks, conversión de eventos y emisión del JWT de ingreso.</summary>
public sealed class JitsiTests
{
    private const string Secreto = "whsec_prueba_ficticio";
    private const string AppId = "vpaas-magic-cookie-prueba";
    private static readonly DateTimeOffset Ahora = new(2026, 11, 18, 3, 0, 0, TimeSpan.Zero);

    private static byte[] Cuerpo(string s) => Encoding.UTF8.GetBytes(s);

    // ---------------------------------------------------------------- Firma del webhook
    [Fact]
    public void Firma_Correcta_EsValida()
    {
        var cuerpo = Cuerpo("{\"a\":1}");
        var cab = FirmaWebhookJaas.Firmar(cuerpo, Secreto, Ahora.ToUnixTimeSeconds());
        Assert.True(FirmaWebhookJaas.FirmaValida(cab, cuerpo, Secreto, Ahora, 600));
    }

    [Fact]
    public void Firma_CuerpoAlterado_NoEsValida()
    {
        var cab = FirmaWebhookJaas.Firmar(Cuerpo("{\"a\":1}"), Secreto, Ahora.ToUnixTimeSeconds());
        Assert.False(FirmaWebhookJaas.FirmaValida(cab, Cuerpo("{\"a\":2}"), Secreto, Ahora, 600));
    }

    [Fact]
    public void Firma_SecretoDistinto_NoEsValida()
    {
        var cuerpo = Cuerpo("{}");
        var cab = FirmaWebhookJaas.Firmar(cuerpo, "otro", Ahora.ToUnixTimeSeconds());
        Assert.False(FirmaWebhookJaas.FirmaValida(cab, cuerpo, Secreto, Ahora, 600));
    }

    [Theory]
    [InlineData(-601)]
    [InlineData(601)]
    public void Firma_MarcaDeTiempoFueraDeTolerancia_NoEsValida(int desfase)
    {
        var cuerpo = Cuerpo("{}");
        var cab = FirmaWebhookJaas.Firmar(cuerpo, Secreto, Ahora.ToUnixTimeSeconds() + desfase);
        Assert.False(FirmaWebhookJaas.FirmaValida(cab, cuerpo, Secreto, Ahora, 600));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1=abc")]
    [InlineData("t=123")]
    [InlineData("t=abc,v1=xyz")]
    public void Firma_CabeceraIncompletaOMalformada_NoEsValida(string? cabecera)
        => Assert.False(FirmaWebhookJaas.FirmaValida(cabecera, Cuerpo("{}"), Secreto, Ahora, 600));

    [Fact]
    public void Firma_EsquemaDistintoDeV1_SeIgnora()
    {
        var cuerpo = Cuerpo("{}");
        var firma = FirmaWebhookJaas.Firmar(cuerpo, Secreto, Ahora.ToUnixTimeSeconds()).Replace(",v1=", ",v0=", StringComparison.Ordinal);
        Assert.False(FirmaWebhookJaas.FirmaValida(firma, cuerpo, Secreto, Ahora, 600));
    }

    [Fact]
    public void Firma_VariasFirmasV1_BastaUnaValida()
    {
        var cuerpo = Cuerpo("{}");
        var t = Ahora.ToUnixTimeSeconds();
        var buena = FirmaWebhookJaas.Firmar(cuerpo, Secreto, t);
        Assert.True(FirmaWebhookJaas.FirmaValida($"{buena},v1=AAAA", cuerpo, Secreto, Ahora, 600));
    }

    [Theory]
    [InlineData("Bearer abc", "Bearer abc", true)]
    [InlineData("Bearer abd", "Bearer abc", false)]
    [InlineData("", "Bearer abc", false)]
    [InlineData(null, "Bearer abc", false)]
    [InlineData("Bearer abc", "", false)]
    public void Autorizacion_SeComparaExacta(string? recibida, string esperada, bool valida)
        => Assert.Equal(valida, FirmaWebhookJaas.AutorizacionValida(recibida, esperada));

    // ---------------------------------------------------------------- Conversión de eventos
    private static string Webhook(string tipo, string fqn = AppId + "/aulacheck-s7-abcd1234", object? ts = null, string data =
        "{\"id\":\"est-3\",\"name\":\"Ana Castillo\",\"email\":\"ana@uth.hn\",\"participantId\":\"p-001\"}")
        => $"{{\"idempotencyKey\":\"k1\",\"eventType\":\"{tipo}\",\"sessionId\":\"s\",\"fqn\":\"{fqn}\",\"timestamp\":{ts ?? 1763434800000L},\"data\":{data}}}";

    [Fact]
    public void Webhook_Ingreso_SeConvierteConIdentidadYHoraUtc()
    {
        var lote = JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_JOINED"), AppId);
        Assert.NotNull(lote);
        Assert.Equal("JitsiJaaS", lote.Proveedor);
        Assert.Equal("aulacheck-s7-abcd1234", lote.IdReunionExterna);
        var e = Assert.Single(lote.Eventos);
        Assert.Equal(TipoEventoReunion.ParticipantJoined, e.Tipo);
        Assert.Equal("p-001", e.IdParticipante);
        Assert.Equal("Ana Castillo", e.NombreMostrado);
        Assert.Equal("ana@uth.hn", e.Email);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1763434800000L).UtcDateTime, e.OcurridoEnUtc);
        Assert.Equal(DateTimeKind.Utc, e.OcurridoEnUtc.Kind);
    }

    [Fact]
    public void Webhook_Salida_SeConvierte()
    {
        var lote = JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_LEFT"), AppId);
        Assert.Equal(TipoEventoReunion.ParticipantLeft, Assert.Single(lote!.Eventos).Tipo);
    }

    [Fact]
    public void Webhook_TimestampEnSegundos_SeInterpretaEnSegundos()
    {
        var lote = JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_JOINED", ts: 1763434800L), AppId);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1763434800L).UtcDateTime, lote!.Eventos[0].OcurridoEnUtc);
    }

    [Theory]
    [InlineData("ROOM_CREATED")]
    [InlineData("ROOM_DESTROYED")]
    [InlineData("RECORDING_UPLOADED")]
    public void Webhook_TipoNoRelevante_SeIgnora(string tipo)
        => Assert.Null(JitsiService.ConvertirWebhook(Webhook(tipo), AppId));

    [Fact]
    public void Webhook_OtraAplicacion_SeIgnora()
        => Assert.Null(JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_JOINED", fqn: "vpaas-magic-cookie-ajena/sala1"), AppId));

    [Theory]
    [InlineData("no es json")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Webhook_CuerpoNoValido_SeIgnora(string cuerpo)
        => Assert.Null(JitsiService.ConvertirWebhook(cuerpo, AppId));

    [Fact]
    public void Webhook_ParticipanteConCaracteresRaros_SeSanea()
    {
        var data = "{\"id\":\"x\",\"name\":\"N\",\"participantId\":\"a/b@c d\"}";
        var lote = JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_JOINED", data: data), AppId);
        Assert.Equal("a-b-c-d", lote!.Eventos[0].IdParticipante);
    }

    [Fact]
    public void Webhook_SinNombreNiCorreo_UsaValoresPorDefecto()
    {
        var data = "{\"id\":\"x\",\"participantId\":\"p1\",\"email\":\"  \"}";
        var e = JitsiService.ConvertirWebhook(Webhook("PARTICIPANT_JOINED", data: data), AppId)!.Eventos[0];
        Assert.Equal("Participante", e.NombreMostrado);
        Assert.Null(e.Email);
    }

    // ---------------------------------------------------------------- JWT de ingreso
    private static (JaasEmisorEnlaces Emisor, RSA Rsa, string Pem) Emisor(bool habilitado = true)
    {
        var rsa = RSA.Create(2048);
        var pem = Path.Combine(Path.GetTempPath(), $"jitsi-test-{Guid.NewGuid():N}.pem");
        File.WriteAllText(pem, rsa.ExportPkcs8PrivateKeyPem());
        var o = new JitsiOptions { Habilitado = habilitado, AppId = AppId, ApiKeyId = AppId + "/k1", RutaClavePrivada = pem, VigenciaEnlaceMinutos = 60 };
        return (new JaasEmisorEnlaces(o, new FixedTime(Ahora)), rsa, pem);
    }

    [Fact]
    public void Enlace_LlevaJwtRs256ConIdentidadYSalaCorrectas()
    {
        var (emisor, rsa, pem) = Emisor();
        try
        {
            var url = emisor.CrearEnlace("aulacheck-s7-abcd1234", new IdentidadReunion("est-3", "Ana Castillo", "ana@uth.hn"), moderador: false);
            Assert.StartsWith($"https://8x8.vc/{AppId}/aulacheck-s7-abcd1234?jwt=", url, StringComparison.Ordinal);
            var partes = url[(url.IndexOf("jwt=", StringComparison.Ordinal) + 4)..].Split('.');
            Assert.Equal(3, partes.Length);

            var cab = JsonNode.Parse(Decodificar(partes[0]))!;
            Assert.Equal("RS256", (string?)cab["alg"]);
            Assert.Equal(AppId + "/k1", (string?)cab["kid"]);

            var carga = JsonNode.Parse(Decodificar(partes[1]))!;
            Assert.Equal("jitsi", (string?)carga["aud"]);
            Assert.Equal("chat", (string?)carga["iss"]);
            Assert.Equal(AppId, (string?)carga["sub"]);
            Assert.Equal("aulacheck-s7-abcd1234", (string?)carga["room"]);
            Assert.Equal("est-3", (string?)carga["context"]!["user"]!["id"]);
            Assert.Equal("ana@uth.hn", (string?)carga["context"]!["user"]!["email"]);
            Assert.Equal("false", (string?)carga["context"]!["user"]!["moderator"]);
            Assert.Equal(Ahora.AddMinutes(60).ToUnixTimeSeconds(), (long)carga["exp"]!);

            var firmado = Encoding.ASCII.GetBytes(partes[0] + "." + partes[1]);
            Assert.True(rsa.VerifyData(firmado, Convert.FromBase64String(Relleno(partes[2])), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        }
        finally
        {
            emisor.Dispose();
            rsa.Dispose();
            File.Delete(pem);
        }
    }

    [Fact]
    public void Enlace_DelDocente_EsModerador()
    {
        var (emisor, rsa, pem) = Emisor();
        try
        {
            var url = emisor.CrearEnlace("sala", new IdentidadReunion("doc-1", "Docente", "d@uth.hn"), moderador: true);
            var carga = JsonNode.Parse(Decodificar(url[(url.IndexOf("jwt=", StringComparison.Ordinal) + 4)..].Split('.')[1]))!;
            Assert.Equal("true", (string?)carga["context"]!["user"]!["moderator"]);
        }
        finally
        {
            emisor.Dispose();
            rsa.Dispose();
            File.Delete(pem);
        }
    }

    [Fact]
    public void Emisor_Apagado_NoEstaHabilitadoYNoEmiteEnlaces()
    {
        var (emisor, rsa, pem) = Emisor(habilitado: false);
        try
        {
            Assert.False(emisor.Habilitado);
            Assert.Throws<InvalidOperationException>(() => emisor.CrearEnlace("s", new IdentidadReunion("i", "n", "e"), false));
        }
        finally
        {
            rsa.Dispose();
            File.Delete(pem);
        }
    }

    [Fact]
    public void Opciones_Habilitadas_ExigenTodaLaConfiguracion()
    {
        var v = new JitsiOptionsValidator();
        Assert.True(v.Validate(null, new JitsiOptions()).Succeeded);
        Assert.True(v.Validate(null, new JitsiOptions { Habilitado = true }).Failed);
        Assert.True(v.Validate(null, new JitsiOptions
        {
            Habilitado = true, AppId = "a", ApiKeyId = "a/k", RutaClavePrivada = "r", WebhookSecret = "s", WebhookAuthorization = "w",
        }).Succeeded);
    }

    private static string Decodificar(string b64url) => Encoding.UTF8.GetString(Convert.FromBase64String(Relleno(b64url)));

    private static string Relleno(string b64url)
    {
        var s = b64url.Replace('-', '+').Replace('_', '/');
        return s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=');
    }

    private sealed class FixedTime(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
