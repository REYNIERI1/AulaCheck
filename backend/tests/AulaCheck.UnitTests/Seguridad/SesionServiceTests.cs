using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Auth;
using AulaCheck.Domain.Entities.Seguridad;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>
/// <see cref="SesionService"/> (Fase 4, parte A): todos los motivos de rechazo de la validación de sesión, su orden
/// de evaluación (qué se descarta SIN ir a la base), el cierre de la sesión actual y el de todas las sesiones.
/// </summary>
public sealed class SesionServiceTests
{
    private const int UsuarioId = 7;
    private const string Jti = "0123456789abcdef0123456789abcdef";

    private static readonly DateTimeOffset T0 = new(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Sello = new("abcdef01-2345-6789-abcd-ef0123456789");

    private readonly SesionesRepositorioFalso _repo = new();
    private readonly RelojFalso _reloj = new(T0);
    private readonly LoggerCaptura<SesionService> _logger = new();
    private readonly JwtOptions _jwt = new() { ClockSkewSeconds = 30 };

    public SesionServiceTests()
    {
        _repo.Estados[UsuarioId] = new EstadoSesionUsuario(UsuarioId, true, Sello);
    }

    private SesionService Servicio() => new(_repo, _reloj, Options.Create(_jwt), _logger);

    private bool SinConsultasALaBase => _repo.EstadosConsultados.Count == 0 && _repo.JtisConsultados.Count == 0;

    // ---------- Validación: caso válido ----------

    [Fact]
    public async Task Valida_UsuarioActivoSelloIgualJtiNoRevocado()
    {
        var resultado = await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti);

        Assert.Equal(ResultadoValidacionSesion.Valida, resultado);
        Assert.Equal([UsuarioId], _repo.EstadosConsultados);
        Assert.Equal([Jti], _repo.JtisConsultados);
    }

    [Theory]
    [InlineData("abcdef01-2345-6789-abcd-ef0123456789")]   // formato D (el que emite JwtTokenService)
    [InlineData("abcdef0123456789abcdef0123456789")]       // formato N
    [InlineData("{abcdef01-2345-6789-abcd-ef0123456789}")] // formato B
    [InlineData("ABCDEF01-2345-6789-ABCD-EF0123456789")]
    public async Task Valida_ElSelloSeComparaComoGuid(string sst)
    {
        // Observación: se acepta cualquier representación que Guid.TryParse reconozca (no solo la que se emite).
        // El sst va firmado, así que esto no abre ninguna vía de ataque.
        Assert.Equal(ResultadoValidacionSesion.Valida, await Servicio().ValidarAsync(UsuarioId, sst, Jti));
    }

    [Fact]
    public async Task Valida_JtiDe64Caracteres_EsElLimite()
    {
        Assert.Equal(ResultadoValidacionSesion.Valida, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), new string('a', TokenRevocado.JtiMaxLength)));
    }

    // ---------- Validación: motivos de rechazo ----------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task UsuarioIdNoPositivo_UsuarioInexistente_SinIrALaBase(int id)
    {
        Assert.Equal(ResultadoValidacionSesion.UsuarioInexistente, await Servicio().ValidarAsync(id, Sello.ToString(), Jti));
        Assert.True(SinConsultasALaBase);
    }

    [Fact]
    public async Task UsuarioQueNoExiste_UsuarioInexistente_YNoConsultaRevocados()
    {
        Assert.Equal(ResultadoValidacionSesion.UsuarioInexistente, await Servicio().ValidarAsync(999, Sello.ToString(), Jti));
        Assert.Equal([999], _repo.EstadosConsultados);
        Assert.Empty(_repo.JtisConsultados);
    }

    [Fact]
    public async Task UsuarioInactivo_UsuarioInactivo_YNoConsultaRevocados()
    {
        _repo.Estados[UsuarioId] = new EstadoSesionUsuario(UsuarioId, false, Sello);

        Assert.Equal(ResultadoValidacionSesion.UsuarioInactivo, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
        Assert.Empty(_repo.JtisConsultados);
    }

    [Fact]
    public async Task UsuarioInactivoYSelloDistinto_PrevaleceInactivo()
    {
        _repo.Estados[UsuarioId] = new EstadoSesionUsuario(UsuarioId, false, Guid.NewGuid());

        Assert.Equal(ResultadoValidacionSesion.UsuarioInactivo, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-es-un-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("abcdef01-2345-6789-abcd-ef012345678")] // un carácter de menos
    public async Task SinSelloOSelloInvalido_SinSello_SinIrALaBase(string? sst)
    {
        Assert.Equal(ResultadoValidacionSesion.SinSello, await Servicio().ValidarAsync(UsuarioId, sst, Jti));
        Assert.True(SinConsultasALaBase);
    }

    [Fact]
    public async Task SinSelloYUsuarioInexistente_SeDescartaSinIrALaBase()
    {
        // Un token anterior a la Fase 4 (sin sst) se rechaza sin consultar al usuario.
        Assert.Equal(ResultadoValidacionSesion.SinSello, await Servicio().ValidarAsync(999, null, Jti));
        Assert.True(SinConsultasALaBase);
    }

    [Fact]
    public async Task SelloDistinto_SelloNoCoincide_YNoConsultaRevocados()
    {
        Assert.Equal(ResultadoValidacionSesion.SelloNoCoincide, await Servicio().ValidarAsync(UsuarioId, Guid.NewGuid().ToString(), Jti));
        Assert.Empty(_repo.JtisConsultados);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task SinJti_SinJti_SinIrALaBase(string? jti)
    {
        Assert.Equal(ResultadoValidacionSesion.SinJti, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), jti));
        Assert.True(SinConsultasALaBase);
    }

    [Fact]
    public async Task JtiDe65Caracteres_SinJti_SinIrALaBase()
    {
        Assert.Equal(ResultadoValidacionSesion.SinJti, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), new string('a', TokenRevocado.JtiMaxLength + 1)));
        Assert.True(SinConsultasALaBase);
    }

    [Fact]
    public async Task JtiRevocado_TokenRevocado()
    {
        _repo.Revocados.Add(Jti);

        Assert.Equal(ResultadoValidacionSesion.TokenRevocado, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
    }

    // ---------- Regresión O-3 (docs/qa/fase-4a-resultados.md): el jti se normaliza igual al revocar y al validar ----------

    [Theory]
    [InlineData("  " + Jti)]
    [InlineData(Jti + "  ")]
    [InlineData(" \t" + Jti + " ")]
    public async Task O3_JtiRevocadoConEspaciosAlrededor_SeReconoce(string jtiDelToken)
    {
        _repo.Revocados.Add(Jti);

        Assert.Equal(ResultadoValidacionSesion.TokenRevocado, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), jtiDelToken));
        Assert.Equal([Jti], _repo.JtisConsultados); // se consulta el jti recortado
    }

    [Fact]
    public async Task O3_LogoutConJtiConEspacios_YValidacionConEseMismoToken_401()
    {
        const string conEspacios = "  " + Jti + " ";
        await Servicio().CerrarSesionAsync(UsuarioId, conEspacios, T0.UtcDateTime.AddHours(1));

        Assert.Equal(Jti, Assert.Single(_repo.Revocaciones).Token.Jti);
        Assert.Equal(ResultadoValidacionSesion.TokenRevocado, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), conEspacios));
    }

    [Fact]
    public async Task O3_JtiDe64ConEspaciosAlrededor_EsValidoTrasRecortar()
    {
        var jti = " " + new string('a', TokenRevocado.JtiMaxLength) + " ";

        Assert.Equal(ResultadoValidacionSesion.Valida, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), jti));
    }

    [Fact]
    public async Task JtiRevocadoDeOtroToken_NoAfecta()
    {
        _repo.Revocados.Add("otro-jti");

        Assert.Equal(ResultadoValidacionSesion.Valida, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
    }

    [Fact]
    public async Task ExcepcionDelRepositorio_SePropaga_NoSeConvierteEnRechazo()
    {
        var servicio = new SesionService(new SesionesQueFallan(), _reloj, Options.Create(_jwt), _logger);

        await Assert.ThrowsAsync<TimeoutException>(() => servicio.ValidarAsync(UsuarioId, Sello.ToString(), Jti));
    }

    [Fact]
    public void ElEnumTieneLosSieteValoresDelContrato()
    {
        Assert.Equal(
            ["Valida", "UsuarioInexistente", "UsuarioInactivo", "SinSello", "SelloNoCoincide", "SinJti", "TokenRevocado"],
            Enum.GetValues<ResultadoValidacionSesion>().Select(v => v.ToString()));
        Assert.Equal(1, (int)ResultadoValidacionSesion.Valida);
    }

    // ---------- Cerrar la sesión actual ----------

    [Fact]
    public async Task CerrarSesion_RevocaElJtiHastaSuExpYCortaLosVencidosConLaTolerancia()
    {
        var exp = new DateTime(2026, 11, 11, 19, 0, 0, DateTimeKind.Utc);

        await Servicio().CerrarSesionAsync(UsuarioId, Jti, exp);

        var (token, corte) = Assert.Single(_repo.Revocaciones);
        Assert.Equal(Jti, token.Jti);
        Assert.Equal(UsuarioId, token.UsuarioId);
        Assert.Equal(exp, token.ExpiraEnUtc);
        Assert.Equal(DateTimeKind.Utc, token.ExpiraEnUtc.Kind);
        Assert.Equal(T0.UtcDateTime, token.RevocadoEnUtc);
        Assert.Equal(T0.UtcDateTime.AddSeconds(-30), corte);
        Assert.Equal(ResultadoValidacionSesion.TokenRevocado, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
    }

    [Fact]
    public async Task CerrarSesion_ExpiracionSinKind_SeMarcaComoUtcSinDesplazarla()
    {
        var exp = new DateTime(2026, 11, 11, 19, 0, 0, DateTimeKind.Unspecified);

        await Servicio().CerrarSesionAsync(UsuarioId, Jti, exp);

        var token = Assert.Single(_repo.Revocaciones).Token;
        Assert.Equal(DateTimeKind.Utc, token.ExpiraEnUtc.Kind);
        Assert.Equal(exp.Ticks, token.ExpiraEnUtc.Ticks);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]   // tolerancia negativa: se trata como 0
    [InlineData(120, 120)]
    public async Task CerrarSesion_ElCorteUsaLaToleranciaConfigurada(int skew, int esperado)
    {
        _jwt.ClockSkewSeconds = skew;

        await Servicio().CerrarSesionAsync(UsuarioId, Jti, T0.UtcDateTime.AddHours(1));

        Assert.Equal(T0.UtcDateTime.AddSeconds(-esperado), Assert.Single(_repo.Revocaciones).VencidosAntesDeUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CerrarSesion_JtiVacio_ArgumentException_SinTocarElRepositorio(string? jti)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => Servicio().CerrarSesionAsync(UsuarioId, jti!, T0.UtcDateTime));
        Assert.Empty(_repo.Revocaciones);
    }

    [Fact]
    public async Task CerrarSesion_JtiDemasiadoLargo_ArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Servicio().CerrarSesionAsync(UsuarioId, new string('x', 65), T0.UtcDateTime));
        Assert.Empty(_repo.Revocaciones);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task CerrarSesion_UsuarioNoPositivo_ArgumentException(int id)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Servicio().CerrarSesionAsync(id, Jti, T0.UtcDateTime));
        Assert.Empty(_repo.Revocaciones);
    }

    [Fact]
    public async Task CerrarSesion_RegistraSoloElUsuarioNuncaElJti()
    {
        await Servicio().CerrarSesionAsync(UsuarioId, Jti, T0.UtcDateTime.AddHours(1));

        var entrada = Assert.Single(_logger.Entradas);
        Assert.Equal(1101, entrada.Evento.Id);
        Assert.Equal(LogLevel.Information, entrada.Nivel);
        Assert.Contains("UsuarioId=7", entrada.Mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(Jti, entrada.Mensaje, StringComparison.Ordinal);
    }

    // ---------- Cerrar todas las sesiones ----------

    [Fact]
    public async Task CerrarTodas_RotaElSello_ElTokenAnteriorQuedaSelloNoCoincide()
    {
        Assert.True(await Servicio().CerrarTodasAsync(UsuarioId));

        Assert.Equal([UsuarioId], _repo.Rotaciones);
        Assert.NotEqual(Sello, _repo.Estados[UsuarioId].SelloSeguridad);
        Assert.Equal(ResultadoValidacionSesion.SelloNoCoincide, await Servicio().ValidarAsync(UsuarioId, Sello.ToString(), Jti));
        var entrada = Assert.Single(_logger.Entradas);
        Assert.Equal(1102, entrada.Evento.Id);
    }

    [Fact]
    public async Task CerrarTodas_UsuarioInexistente_False_SinLog()
    {
        Assert.False(await Servicio().CerrarTodasAsync(999));
        Assert.Empty(_logger.Entradas);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CerrarTodas_UsuarioNoPositivo_False_SinIrALaBase(int id)
    {
        Assert.False(await Servicio().CerrarTodasAsync(id));
        Assert.Empty(_repo.Rotaciones);
    }

    [Fact]
    public void Constructor_ArgumentosNulos_Lanzan()
    {
        var opciones = Options.Create(_jwt);
        Assert.Throws<ArgumentNullException>(() => new SesionService(null!, _reloj, opciones, _logger));
        Assert.Throws<ArgumentNullException>(() => new SesionService(_repo, null!, opciones, _logger));
        Assert.Throws<ArgumentNullException>(() => new SesionService(_repo, _reloj, null!, _logger));
        Assert.Throws<ArgumentNullException>(() => new SesionService(_repo, _reloj, opciones, null!));
    }

    /// <summary>Repositorio que simula una caída de la base de datos.</summary>
    private sealed class SesionesQueFallan : ISesionesRepository
    {
        public Task<EstadoSesionUsuario?> ObtenerEstadoSesionAsync(int usuarioId, CancellationToken cancellationToken = default)
            => throw new TimeoutException("Simulación: la base no responde.");

        public Task<bool> EstaRevocadoAsync(string jti, CancellationToken cancellationToken = default)
            => throw new TimeoutException("Simulación: la base no responde.");

        public Task RevocarAsync(TokenRevocado token, DateTime vencidosAntesDeUtc, CancellationToken cancellationToken = default)
            => throw new TimeoutException("Simulación: la base no responde.");

        public Task<bool> RotarSelloSeguridadAsync(int usuarioId, CancellationToken cancellationToken = default)
            => throw new TimeoutException("Simulación: la base no responde.");
    }
}
