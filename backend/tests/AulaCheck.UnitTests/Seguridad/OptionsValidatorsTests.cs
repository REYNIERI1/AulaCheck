using System.Text;
using AulaCheck.Application.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>
/// <see cref="JwtOptionsValidator"/> y <see cref="AuthOptionsValidator"/>: la API no arranca sin una clave válida
/// y los mensajes de error NUNCA incluyen la clave.
/// </summary>
public sealed class OptionsValidatorsTests
{
    private static JwtOptions JwtValidas(string? clave) => new()
    {
        Issuer = "AulaCheck.Api",
        Audience = "AulaCheck.Clients",
        SigningKey = clave,
        ExpirationMinutes = 60,
        ClockSkewSeconds = 30,
    };

    private static string Base64DeBytes(int n) => Convert.ToBase64String(Enumerable.Range(1, n).Select(i => (byte)(i * 7)).ToArray());

    public static TheoryData<string?> ClavesInvalidas => new()
    {
        null,
        "",
        "   ",
        Base64DeBytes(31),                          // Base64 válido de 31 bytes
        Base64DeBytes(16),
        new string('k', 31),                        // 31 bytes UTF-8 (no Base64: 31 no es múltiplo de 4)
        "clave-corta-con-guiones-31bytes",          // 31 bytes UTF-8, no Base64
        Base64DeBytes(30) + "  ",                   // 40 caracteres que decodifican a 30 bytes
    };

    [Theory]
    [MemberData(nameof(ClavesInvalidas))]
    public void Jwt_ClaveAusenteOMenorDe32Bytes_FallaSinMostrarLaClave(string? clave)
    {
        var resultado = new JwtOptionsValidator().Validate(null, JwtValidas(clave));

        Assert.True(resultado.Failed);
        Assert.Contains("Jwt:SigningKey", resultado.FailureMessage, StringComparison.Ordinal);
        if (!string.IsNullOrWhiteSpace(clave))
        {
            Assert.DoesNotContain(clave.Trim(), resultado.FailureMessage, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(32)]
    [InlineData(64)]
    public void Jwt_ClaveBase64DeAlMenos32Bytes_EsValida(int bytes)
    {
        Assert.True(new JwtOptionsValidator().Validate(null, JwtValidas(Base64DeBytes(bytes))).Succeeded);
    }

    [Fact]
    public void Jwt_ClaveTextoDe32BytesUtf8_EsValida()
    {
        var clave = "clave-de-prueba-utf8-de-32-bytes";
        Assert.Equal(32, Encoding.UTF8.GetByteCount(clave));

        Assert.True(new JwtOptionsValidator().Validate(null, JwtValidas(clave)).Succeeded);
    }

    [Fact]
    public void JwtOptions_DecodificarClave_Base64OUtf8()
    {
        Assert.Empty(JwtOptions.DecodificarClave(null));
        Assert.Empty(JwtOptions.DecodificarClave(" "));
        Assert.Equal(32, JwtOptions.DecodificarClave(Base64DeBytes(32)).Length);
        Assert.Equal(Encoding.UTF8.GetBytes("no-es-base64!"), JwtOptions.DecodificarClave("no-es-base64!"));
    }

    [Theory]
    [InlineData("", "AulaCheck.Clients", 60, 30, "Jwt:Issuer")]
    [InlineData("AulaCheck.Api", " ", 60, 30, "Jwt:Audience")]
    [InlineData("AulaCheck.Api", "AulaCheck.Clients", 0, 30, "Jwt:ExpirationMinutes")]
    [InlineData("AulaCheck.Api", "AulaCheck.Clients", 1441, 30, "Jwt:ExpirationMinutes")]
    [InlineData("AulaCheck.Api", "AulaCheck.Clients", 60, -1, "Jwt:ClockSkewSeconds")]
    [InlineData("AulaCheck.Api", "AulaCheck.Clients", 60, 301, "Jwt:ClockSkewSeconds")]
    public void Jwt_OtrosCamposInvalidos_Fallan(string issuer, string audience, int minutos, int skew, string campo)
    {
        var clave = Base64DeBytes(32);
        var opciones = new JwtOptions { Issuer = issuer, Audience = audience, SigningKey = clave, ExpirationMinutes = minutos, ClockSkewSeconds = skew };

        var resultado = new JwtOptionsValidator().Validate(null, opciones);

        Assert.True(resultado.Failed);
        Assert.Contains(campo, resultado.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(clave, resultado.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 1440, 0, 300)]
    [InlineData(60, 60, 30, 30)]
    public void Jwt_LimitesValidos(int minutosA, int minutosB, int skewA, int skewB)
    {
        var v = new JwtOptionsValidator();
        Assert.True(v.Validate(null, new JwtOptions { Issuer = "i", Audience = "a", SigningKey = Base64DeBytes(32), ExpirationMinutes = minutosA, ClockSkewSeconds = skewA }).Succeeded);
        Assert.True(v.Validate(null, new JwtOptions { Issuer = "i", Audience = "a", SigningKey = Base64DeBytes(32), ExpirationMinutes = minutosB, ClockSkewSeconds = skewB }).Succeeded);
    }

    [Fact]
    public void Jwt_ConLaCanalizacionDeOpciones_LanzaOptionsValidationExceptionSinLaClave()
    {
        const string clave = "clave-secreta-corta"; // 19 bytes
        var services = new ServiceCollection();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddOptions<JwtOptions>().Configure(o =>
        {
            o.Issuer = "AulaCheck.Api";
            o.Audience = "AulaCheck.Clients";
            o.SigningKey = clave;
        });
        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.DoesNotContain(clave, ex.Message, StringComparison.Ordinal);
        Assert.All(ex.Failures, f => Assert.DoesNotContain(clave, f, StringComparison.Ordinal));
    }

    [Fact]
    public void Auth_ValoresPorDefecto_SonValidosYCoincidenConElContrato()
    {
        var opciones = new AuthOptions();

        Assert.True(new AuthOptionsValidator().Validate(null, opciones).Succeeded);
        Assert.Equal(5, opciones.Lockout.MaxFailedAttempts);
        Assert.Equal(15, opciones.Lockout.LockoutMinutes);
        Assert.Equal(10, opciones.RateLimit.PermitLimit);
        Assert.Equal(60, opciones.RateLimit.WindowSeconds);
        Assert.Equal(60, new JwtOptions().ExpirationMinutes);
        Assert.Equal(30, new JwtOptions().ClockSkewSeconds);
    }

    [Theory]
    [InlineData(0, 15, 10, 60, "MaxFailedAttempts")]
    [InlineData(5, 0, 10, 60, "LockoutMinutes")]
    [InlineData(5, 15, 0, 60, "PermitLimit")]
    [InlineData(5, 15, 10, 0, "WindowSeconds")]
    [InlineData(-1, 15, 10, 60, "MaxFailedAttempts")]
    public void Auth_ValoresNoPositivos_Fallan(int max, int minutos, int permit, int ventana, string campo)
    {
        var opciones = new AuthOptions
        {
            Lockout = new LockoutOptions { MaxFailedAttempts = max, LockoutMinutes = minutos },
            RateLimit = new RateLimitOptions { PermitLimit = permit, WindowSeconds = ventana },
        };

        var resultado = new AuthOptionsValidator().Validate(null, opciones);

        Assert.True(resultado.Failed);
        Assert.Contains(campo, resultado.FailureMessage, StringComparison.Ordinal);
    }
}
