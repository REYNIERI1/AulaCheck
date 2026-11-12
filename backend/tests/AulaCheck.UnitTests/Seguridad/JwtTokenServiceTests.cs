using System.Text;
using System.Text.Json;
using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Application.Auth;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>
/// <see cref="JwtTokenService"/>: claims exactos, tiempos, emisor, audiencia y algoritmo. Usa una clave de PRUEBA
/// generada aquí (nunca la clave real de desarrollo).
/// </summary>
public sealed class JwtTokenServiceTests
{
    // Clave de prueba: 32 bytes aleatorios por ejecución, en Base64.
    private static readonly byte[] ClaveBytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
    private static readonly string Clave = Convert.ToBase64String(ClaveBytes);

    // Instante con fracción de segundo: el servicio debe truncarlo a segundos enteros.
    private static readonly DateTimeOffset Ahora = new DateTimeOffset(2026, 11, 11, 18, 0, 0, TimeSpan.Zero).AddMilliseconds(750);
    private static readonly long AhoraUnix = new DateTimeOffset(2026, 11, 11, 18, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static JwtOptions Opciones(string? clave = null, int minutos = 60) => new()
    {
        Issuer = "AulaCheck.Api",
        Audience = "AulaCheck.Clients",
        SigningKey = clave ?? Clave,
        ExpirationMinutes = minutos,
        ClockSkewSeconds = 30,
    };

    private static JwtTokenService Servicio(JwtOptions? opciones = null)
        => new(Options.Create(opciones ?? Opciones()), new RelojFalso(Ahora));

    // Sello de seguridad fijo (Fase 4): el emisor exige un sello distinto de Guid.Empty.
    private static readonly Guid Sello = new("5c1d7e2a-3b4f-4a6e-9d8c-0123456789ab");

    private static DatosToken Datos(RolUsuario rol, int? docenteId = null, int? estudianteId = null)
        => new(42, "docente01@demo.aulacheck.test", "[DEMO] Docente Uno", rol, docenteId, estudianteId) { SelloSeguridad = Sello };

    private static Dictionary<string, JsonElement> Payload(string token)
    {
        var partes = token.Split('.');
        var json = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(partes[1]));
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
    }

    private static Dictionary<string, JsonElement> Header(string token)
    {
        var json = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(token.Split('.')[0]));
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
    }

    [Fact]
    public void Docente_ClaimsExactos()
    {
        var token = Servicio().CrearToken(Datos(RolUsuario.Docente, docenteId: 7));
        var p = Payload(token.AccessToken);

        Assert.Equal(
            new[] { "aud", "docente_id", "email", "exp", "iat", "iss", "jti", "name", "nbf", "role", "sst", "sub" },
            p.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("42", p["sub"].GetString());
        Assert.Equal("docente01@demo.aulacheck.test", p["email"].GetString());
        Assert.Equal("[DEMO] Docente Uno", p["name"].GetString());
        Assert.Equal("Docente", p["role"].GetString());
        Assert.Equal("7", p["docente_id"].GetString());
        Assert.Equal("AulaCheck.Api", p["iss"].GetString());
        Assert.Equal("AulaCheck.Clients", p["aud"].GetString());
        Assert.Equal(32, p["jti"].GetString()!.Length);
        Assert.Equal("5c1d7e2a-3b4f-4a6e-9d8c-0123456789ab", p["sst"].GetString());
    }

    [Fact]
    public void Estudiante_TieneEstudianteIdYNoDocenteId()
    {
        var p = Payload(Servicio().CrearToken(Datos(RolUsuario.Estudiante, estudianteId: 9)).AccessToken);

        Assert.Equal("Estudiante", p["role"].GetString());
        Assert.Equal("9", p["estudiante_id"].GetString());
        Assert.False(p.ContainsKey("docente_id"));
    }

    [Theory]
    [InlineData(RolUsuario.Administrador)]
    [InlineData(RolUsuario.Estudiante)] // estudiante sin ficha
    public void SinPerfil_NoIncluyeDocenteIdNiEstudianteId(RolUsuario rol)
    {
        var p = Payload(Servicio().CrearToken(Datos(rol)).AccessToken);

        Assert.Equal(rol.ToString(), p["role"].GetString());
        Assert.False(p.ContainsKey("docente_id"));
        Assert.False(p.ContainsKey("estudiante_id"));
        Assert.Equal(11, p.Count); // sub, email, name, role, jti, sst, iat, nbf, exp, iss, aud
    }

    [Fact]
    public void Tiempos_IatNbfTruncadosYExpIgualAIatMas60Minutos()
    {
        var token = Servicio().CrearToken(Datos(RolUsuario.Docente));
        var p = Payload(token.AccessToken);

        Assert.Equal(AhoraUnix, p["iat"].GetInt64());
        Assert.Equal(AhoraUnix, p["nbf"].GetInt64());
        Assert.Equal(AhoraUnix + 3600, p["exp"].GetInt64());
        Assert.Equal(3600, token.ExpiresInSeconds);
        Assert.Equal(DateTimeKind.Utc, token.ExpiresAtUtc.Kind);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(AhoraUnix + 3600).UtcDateTime, token.ExpiresAtUtc);
    }

    [Fact]
    public void Tiempos_RespetanExpirationMinutes()
    {
        var token = Servicio(Opciones(minutos: 5)).CrearToken(Datos(RolUsuario.Docente));
        var p = Payload(token.AccessToken);

        Assert.Equal(p["iat"].GetInt64() + 300, p["exp"].GetInt64());
        Assert.Equal(300, token.ExpiresInSeconds);
    }

    [Fact]
    public void Jti_EsUnicoEnCadaToken()
    {
        var servicio = Servicio();
        var jtis = Enumerable.Range(0, 50)
            .Select(_ => Payload(servicio.CrearToken(Datos(RolUsuario.Docente)).AccessToken)["jti"].GetString())
            .ToList();

        Assert.Equal(50, jtis.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Cabecera_AlgHS256YTypJwt()
    {
        var h = Header(Servicio().CrearToken(Datos(RolUsuario.Docente)).AccessToken);

        Assert.Equal("HS256", h["alg"].GetString());
        Assert.Equal("JWT", h["typ"].GetString());
        Assert.False(h.ContainsKey("kid"));
    }

    [Fact]
    public async Task Firma_SeValidaConLaClaveEmisorYAudiencia()
    {
        var token = Servicio().CrearToken(Datos(RolUsuario.Docente, docenteId: 7)).AccessToken;
        var parametros = new TokenValidationParameters
        {
            ValidIssuer = "AulaCheck.Api",
            ValidAudience = "AulaCheck.Clients",
            IssuerSigningKey = new SymmetricSecurityKey(ClaveBytes),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = false,
        };

        var resultado = await new JsonWebTokenHandler().ValidateTokenAsync(token, parametros);

        Assert.True(resultado.IsValid, resultado.Exception?.Message);

        // Con otra clave, la firma no valida.
        parametros.IssuerSigningKey = new SymmetricSecurityKey(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        Assert.False((await new JsonWebTokenHandler().ValidateTokenAsync(token, parametros)).IsValid);
    }

    [Fact]
    public async Task ClaveUtf8NoBase64_DeAlMenos32Bytes_SeUsaComoBytesUtf8()
    {
        const string claveTexto = "clave-de-prueba-no-base64-!!-de-40-bytes"; // contiene '-' y '!': no es Base64
        var token = Servicio(Opciones(claveTexto)).CrearToken(Datos(RolUsuario.Docente)).AccessToken;

        var handler = new JsonWebTokenHandler();
        var resultado = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "AulaCheck.Api",
            ValidAudience = "AulaCheck.Clients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(claveTexto)),
            ValidateLifetime = false,
        });
        Assert.True(resultado.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("QaK3y-x9")]
    [InlineData("QaK3y-x9-de-31-bytes-0123456789")]
    public void ClaveAusenteOCorta_LanzaSinRevelarLaClave(string? clave)
    {
        var opciones = Opciones();
        opciones.SigningKey = clave;

        var ex = Assert.Throws<InvalidOperationException>(() => Servicio(opciones).CrearToken(Datos(RolUsuario.Docente)));

        if (!string.IsNullOrEmpty(clave))
        {
            Assert.DoesNotContain(clave, ex.Message, StringComparison.Ordinal);
        }
    }

    // ---------- Fase 4: claim sst ----------

    [Theory]
    [InlineData(RolUsuario.Administrador)]
    [InlineData(RolUsuario.Docente)]
    [InlineData(RolUsuario.Estudiante)]
    public void Sst_EsElSelloDelUsuarioEnFormatoD(RolUsuario rol)
    {
        var sello = Guid.NewGuid();
        var datos = Datos(rol) with { SelloSeguridad = sello };

        var p = Payload(Servicio().CrearToken(datos).AccessToken);

        Assert.Equal(JsonValueKind.String, p["sst"].ValueKind);
        Assert.Equal(sello.ToString("D"), p["sst"].GetString());
        Assert.True(Guid.TryParseExact(p["sst"].GetString(), "D", out var leido));
        Assert.Equal(sello, leido);
    }

    [Fact]
    public void Sst_DosSellosDistintos_TokensConSstDistinto()
    {
        var servicio = Servicio();
        var a = Payload(servicio.CrearToken(Datos(RolUsuario.Docente) with { SelloSeguridad = Guid.NewGuid() }).AccessToken)["sst"].GetString();
        var b = Payload(servicio.CrearToken(Datos(RolUsuario.Docente) with { SelloSeguridad = Guid.NewGuid() }).AccessToken)["sst"].GetString();

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Sst_MismoSelloEnVariosTokens_SeRepiteYElJtiNo()
    {
        var servicio = Servicio();
        var t1 = Payload(servicio.CrearToken(Datos(RolUsuario.Docente)).AccessToken);
        var t2 = Payload(servicio.CrearToken(Datos(RolUsuario.Docente)).AccessToken);

        Assert.Equal(t1["sst"].GetString(), t2["sst"].GetString());
        Assert.NotEqual(t1["jti"].GetString(), t2["jti"].GetString());
    }

    [Fact]
    public void SelloGuidEmpty_LanzaArgumentException()
    {
        var datos = Datos(RolUsuario.Docente) with { SelloSeguridad = Guid.Empty };

        var ex = Assert.Throws<ArgumentException>(() => Servicio().CrearToken(datos));

        Assert.Equal("datos", ex.ParamName);
    }

    [Fact]
    public void DatosTokenSinSello_PorDefectoGuidEmpty_LanzaArgumentException()
    {
        // Regresión de la Fase 4: un DatosToken construido como en la Fase 3 (sin SelloSeguridad) no emite token.
        var datos = new DatosToken(42, "docente01@demo.aulacheck.test", "[DEMO] Docente Uno", RolUsuario.Docente, 7, null);

        Assert.Equal(Guid.Empty, datos.SelloSeguridad);
        Assert.Throws<ArgumentException>(() => Servicio().CrearToken(datos));
    }

    [Fact]
    public void SelloGuidEmpty_ConClaveCorta_PrevaleceElErrorDeClave()
    {
        var opciones = Opciones();
        opciones.SigningKey = "corta";
        var datos = Datos(RolUsuario.Docente) with { SelloSeguridad = Guid.Empty };

        Assert.Throws<InvalidOperationException>(() => Servicio(opciones).CrearToken(datos));
    }

    [Fact]
    public void Constructor_ArgumentosNulos_Lanzan()
    {
        Assert.Throws<ArgumentNullException>(() => new JwtTokenService(null!, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() => new JwtTokenService(Options.Create(Opciones()), null!));
        Assert.Throws<ArgumentNullException>(() => Servicio().CrearToken(null!));
    }
}
