using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Auth;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>
/// Pruebas unitarias de <see cref="AuthService"/> con repositorios, hash, emisor de tokens y reloj falsos.
/// Secuencia de bloqueo (docs/contrato-api.md, "Precisiones"): la 5.ª contraseña incorrecta responde 401 y bloquea;
/// los intentos siguientes responden 429 hasta que vence el bloqueo.
/// </summary>
public sealed class AuthServiceTests
{
    private const string Password = "Qa.Correcta-2026!";
    private const string PasswordIncorrecta = "Qa.Incorrecta-2026!";

    private static readonly DateTimeOffset T0 = new(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);

    private readonly RepositorioUsuariosFalso _repo = new();
    private readonly PerfilesFalsos _perfiles = new();
    private readonly HasherFalso _hasher = new();
    private readonly TokensFalsos _tokens = new();
    private readonly RelojFalso _reloj = new(T0);
    private readonly LoggerCaptura<AuthService> _logger = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _repo.Usuarios.Add(UsuariosDePrueba.Crear(1, "docente01@qa.aulacheck.test", Password, RolUsuario.Docente));
        _repo.Usuarios.Add(UsuariosDePrueba.Crear(2, "estudiante01@qa.aulacheck.test", Password, RolUsuario.Estudiante));
        _repo.Usuarios.Add(UsuariosDePrueba.Crear(3, "admin@qa.aulacheck.test", Password, RolUsuario.Administrador));
        _repo.Usuarios.Add(UsuariosDePrueba.Crear(4, "inactivo@qa.aulacheck.test", Password, RolUsuario.Estudiante, activo: false));
        _repo.Usuarios.Add(UsuariosDePrueba.Crear(5, "sinficha@qa.aulacheck.test", Password, RolUsuario.Estudiante));
        _perfiles.Docentes[1] = new PerfilDocente(501, "QA-D01", "Informática");
        _perfiles.Estudiantes[2] = new PerfilEstudiante(701, "QA-0001", "estudiante01@qa.aulacheck.test");

        var options = Options.Create(new AuthOptions
        {
            Lockout = new LockoutOptions { MaxFailedAttempts = 5, LockoutMinutes = 15 },
        });
        _sut = new AuthService(_repo, _perfiles, _hasher, _tokens, options, _reloj, _logger);
    }

    private Domain.Entities.Seguridad.Usuario Usuario(int id) => _repo.Usuarios.Single(u => u.Id == id);

    // ---------- Normalización y caso exitoso ----------

    [Theory]
    [InlineData("docente01@qa.aulacheck.test")]
    [InlineData("  DOCENTE01@QA.AulaCheck.Test  ")]
    [InlineData("\tDocente01@qa.aulacheck.test\n")]
    public async Task Login_NormalizaElEmailAntesDeConsultar(string email)
    {
        var resultado = await _sut.LoginAsync(email, Password);

        Assert.Equal(EstadoLogin.Exitoso, resultado.Estado);
        Assert.Equal(["docente01@qa.aulacheck.test"], _repo.EmailsConsultados);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  Ab@C.d ", "ab@c.d")]
    public void NormalizarEmail_RecortaYPasaAMinusculasInvariantes(string? entrada, string esperado)
    {
        Assert.Equal(esperado, AuthService.NormalizarEmail(entrada));
    }

    [Theory]
    [InlineData("docente01@demo.aulacheck.test", "do***@demo.aulacheck.test")]
    [InlineData("ab@x.test", "ab***@x.test")]
    [InlineData("a@x.test", "a***@x.test")]
    [InlineData("  Docente01@Demo.AulaCheck.Test ", "do***@demo.aulacheck.test")]
    [InlineData("sin-arroba", "***")]
    [InlineData(null, "***")]
    public void EnmascararEmail_MuestraSoloDosLetrasYElDominio(string? email, string esperado)
    {
        Assert.Equal(esperado, AuthService.EnmascararEmail(email));
    }

    [Fact]
    public async Task Login_Exitoso_DevuelveSesionConLosDatosDelUsuario()
    {
        var resultado = await _sut.LoginAsync("docente01@qa.aulacheck.test", Password);

        Assert.Equal(EstadoLogin.Exitoso, resultado.Estado);
        Assert.Null(resultado.ReintentarEnSegundos);
        var sesion = Assert.IsType<SesionIniciada>(resultado.Sesion);
        Assert.Equal("token-falso-1", sesion.Token.AccessToken);
        Assert.Equal(new UsuarioAutenticado(1, "docente01@qa.aulacheck.test", "[QA] Usuario 1", "Docente"), sesion.Usuario);
    }

    [Theory]
    [InlineData(1, RolUsuario.Docente, 501, null)]
    [InlineData(2, RolUsuario.Estudiante, null, 701)]
    [InlineData(3, RolUsuario.Administrador, null, null)]
    [InlineData(5, RolUsuario.Estudiante, null, null)] // estudiante sin ficha: sin estudiante_id
    public async Task Login_Exitoso_EmiteElTokenConLosIdsDePerfilQueCorresponden(int id, RolUsuario rol, int? docenteId, int? estudianteId)
    {
        var resultado = await _sut.LoginAsync(Usuario(id).Email, Password);

        Assert.Equal(EstadoLogin.Exitoso, resultado.Estado);
        var datos = Assert.Single(_tokens.Emitidos);
        Assert.Equal(id, datos.UsuarioId);
        Assert.Equal(rol, datos.Rol);
        Assert.Equal(Usuario(id).Email, datos.Email);
        Assert.Equal(Usuario(id).NombreCompleto, datos.NombreCompleto);
        Assert.Equal(docenteId, datos.DocenteId);
        Assert.Equal(estudianteId, datos.EstudianteId);
    }

    [Fact]
    public async Task Login_Exitoso_ReiniciaElContadorYActualizaUltimoAcceso()
    {
        var u = Usuario(1);
        for (var i = 0; i < 4; i++)
        {
            await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        }

        Assert.Equal(4, u.IntentosFallidosConsecutivos);
        _reloj.Avanzar(TimeSpan.FromSeconds(7));
        var guardadosAntes = _repo.Guardados;

        var resultado = await _sut.LoginAsync(u.Email, Password);

        Assert.Equal(EstadoLogin.Exitoso, resultado.Estado);
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Equal(T0.AddSeconds(7).UtcDateTime, u.UltimoAccesoUtc);
        Assert.Equal(guardadosAntes + 1, _repo.Guardados);

        // Tras el reinicio, hacen falta otras 5 contraseñas incorrectas para bloquear.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(EstadoLogin.CredencialesInvalidas, (await _sut.LoginAsync(u.Email, PasswordIncorrecta)).Estado);
        }

        Assert.False(u.EstaBloqueado(_reloj.GetUtcNow().UtcDateTime));
    }

    // ---------- Correo inexistente / usuario inactivo ----------

    [Fact]
    public async Task Login_UsuarioInexistente_Devuelve401YVerificaContraElHashFicticio()
    {
        var resultado = await _sut.LoginAsync("noexiste@qa.aulacheck.test", "Cualquier.Clave-1");

        Assert.Equal(EstadoLogin.CredencialesInvalidas, resultado.Estado);
        Assert.Null(resultado.Sesion);
        Assert.Null(resultado.ReintentarEnSegundos);

        // Se ejecutó exactamente una verificación, con la contraseña recibida y contra un hash que no es de ningún usuario.
        var (hash, password) = Assert.Single(_hasher.Verificaciones);
        Assert.Equal("Cualquier.Clave-1", password);
        Assert.False(string.IsNullOrEmpty(hash));
        Assert.DoesNotContain(_repo.Usuarios, u => u.PasswordHash == hash);

        Assert.Empty(_tokens.Emitidos);
        Assert.Equal(0, _repo.Guardados);
    }

    [Fact]
    public async Task Login_UsuarioInexistente_ElHashFicticioSeReutiliza()
    {
        await _sut.LoginAsync("noexiste1@qa.aulacheck.test", "x");
        await _sut.LoginAsync("noexiste2@qa.aulacheck.test", "y");

        Assert.Equal(2, _hasher.Verificaciones.Count);
        Assert.Equal(_hasher.Verificaciones[0].Hash, _hasher.Verificaciones[1].Hash);
    }

    [Theory]
    [InlineData(Password)]
    [InlineData(PasswordIncorrecta)]
    public async Task Login_UsuarioInactivo_Devuelve401SinTocarElContador(string password)
    {
        var u = Usuario(4);

        for (var i = 0; i < 7; i++)
        {
            var resultado = await _sut.LoginAsync(u.Email, password);
            Assert.Equal(EstadoLogin.CredencialesInvalidas, resultado.Estado);
        }

        // Mismo costo: se verifica la contraseña aunque esté inactivo.
        Assert.Equal(7, _hasher.Verificaciones.Count);
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Null(u.UltimoAccesoUtc);
        Assert.Empty(_tokens.Emitidos);
    }

    // ---------- Bloqueo por cuenta ----------

    [Fact]
    public async Task Login_ContrasenaIncorrecta_IncrementaElContadorYLaQuintaBloquea()
    {
        var u = Usuario(2);

        for (var intento = 1; intento <= 4; intento++)
        {
            var r = await _sut.LoginAsync(u.Email, PasswordIncorrecta);
            Assert.Equal(EstadoLogin.CredencialesInvalidas, r.Estado);
            Assert.Equal(intento, u.IntentosFallidosConsecutivos);
            Assert.Null(u.BloqueadoHastaUtc);
        }

        var quinta = await _sut.LoginAsync(u.Email, PasswordIncorrecta);

        Assert.Equal(EstadoLogin.CredencialesInvalidas, quinta.Estado); // 401, no 429
        Assert.Null(quinta.ReintentarEnSegundos);
        Assert.Equal(T0.AddMinutes(15).UtcDateTime, u.BloqueadoHastaUtc);
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Equal(5, _repo.Guardados); // cada intento fallido se persiste
        Assert.Contains(_logger.Entradas, e => e.Evento.Id == 1003);
    }

    [Fact]
    public async Task Login_SextaVez_Devuelve429ConLosSegundosRestantes()
    {
        var u = Usuario(2);
        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        }

        var sexta = await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        Assert.Equal(EstadoLogin.Bloqueado, sexta.Estado);
        Assert.Equal(900, sexta.ReintentarEnSegundos);

        _reloj.Avanzar(TimeSpan.FromSeconds(10.4));
        var septima = await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        Assert.Equal(EstadoLogin.Bloqueado, septima.Estado);
        Assert.Equal(890, septima.ReintentarEnSegundos); // ceil(889.6)

        // Durante el bloqueo, ni siquiera la contraseña correcta entra, y no se emiten tokens.
        var correcta = await _sut.LoginAsync(u.Email, Password);
        Assert.Equal(EstadoLogin.Bloqueado, correcta.Estado);
        Assert.Null(correcta.Sesion);
        Assert.Empty(_tokens.Emitidos);

        // Los intentos durante el bloqueo no cuentan ni extienden el bloqueo.
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Equal(T0.AddMinutes(15).UtcDateTime, u.BloqueadoHastaUtc);
    }

    [Fact]
    public async Task Login_Bloqueado_ElUltimoSegundoRedondeaA1()
    {
        var u = Usuario(2);
        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        }

        _reloj.Avanzar(TimeSpan.FromMinutes(15) - TimeSpan.FromMilliseconds(1));
        var r = await _sut.LoginAsync(u.Email, Password);

        Assert.Equal(EstadoLogin.Bloqueado, r.Estado);
        Assert.Equal(1, r.ReintentarEnSegundos);
    }

    [Fact]
    public async Task Login_VencidoElBloqueo_SePuedeVolverAEntrar()
    {
        var u = Usuario(1);
        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        }

        _reloj.Avanzar(TimeSpan.FromMinutes(15)); // exactamente en BloqueadoHastaUtc: ya no está bloqueado

        var r = await _sut.LoginAsync(u.Email, Password);

        Assert.Equal(EstadoLogin.Exitoso, r.Estado);
        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Equal(_reloj.GetUtcNow().UtcDateTime, u.UltimoAccesoUtc);
    }

    [Fact]
    public async Task Login_VencidoElBloqueo_UnaContrasenaIncorrectaEmpiezaUnConteoNuevo()
    {
        var u = Usuario(1);
        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(u.Email, PasswordIncorrecta);
        }

        _reloj.Avanzar(TimeSpan.FromMinutes(16));

        var r = await _sut.LoginAsync(u.Email, PasswordIncorrecta);

        Assert.Equal(EstadoLogin.CredencialesInvalidas, r.Estado);
        Assert.Equal(1, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
    }

    [Fact]
    public async Task Login_ElBloqueoEsPorCuenta_OtraCuentaNoSeAfecta()
    {
        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(Usuario(2).Email, PasswordIncorrecta);
        }

        var otra = await _sut.LoginAsync(Usuario(1).Email, Password);

        Assert.Equal(EstadoLogin.Exitoso, otra.Estado);
    }

    [Fact]
    public async Task Login_RespetaLaConfiguracionDelBloqueo()
    {
        var sut = new AuthService(
            _repo, _perfiles, _hasher, _tokens,
            Options.Create(new AuthOptions { Lockout = new LockoutOptions { MaxFailedAttempts = 2, LockoutMinutes = 1 } }),
            _reloj, _logger);
        var u = Usuario(1);

        Assert.Equal(EstadoLogin.CredencialesInvalidas, (await sut.LoginAsync(u.Email, PasswordIncorrecta)).Estado);
        Assert.Equal(EstadoLogin.CredencialesInvalidas, (await sut.LoginAsync(u.Email, PasswordIncorrecta)).Estado);
        var r = await sut.LoginAsync(u.Email, Password);

        Assert.Equal(EstadoLogin.Bloqueado, r.Estado);
        Assert.Equal(60, r.ReintentarEnSegundos);
    }

    // ---------- Logs ----------

    [Fact]
    public async Task Login_Logs_NoContienenContrasenasHashesNiTokensYEnmascaranElCorreo()
    {
        await _sut.LoginAsync("docente01@qa.aulacheck.test", PasswordIncorrecta);
        await _sut.LoginAsync("noexiste@qa.aulacheck.test", PasswordIncorrecta);
        await _sut.LoginAsync("docente01@qa.aulacheck.test", Password);

        Assert.NotEmpty(_logger.Entradas);
        Assert.All(_logger.Entradas, e =>
        {
            Assert.DoesNotContain(Password, e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain(PasswordIncorrecta, e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain(HasherFalso.Prefijo, e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("token-falso", e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("docente01@", e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("noexiste@", e.Mensaje, StringComparison.Ordinal);
        });
        Assert.Contains(_logger.Entradas, e => e.Nivel == LogLevel.Warning && e.Mensaje.Contains("do***@qa.aulacheck.test", StringComparison.Ordinal));
        Assert.Contains(_logger.Entradas, e => e.Nivel == LogLevel.Warning && e.Mensaje.Contains("no***@qa.aulacheck.test", StringComparison.Ordinal));
        Assert.Contains(_logger.Entradas, e => e.Evento.Id == 1001 && e.Mensaje.Contains("UsuarioId=1", StringComparison.Ordinal));
    }

    // ---------- Usuario actual (/me) ----------

    [Fact]
    public async Task UsuarioActual_Docente_IncluyeSuPerfilYNoElDeEstudiante()
    {
        await _sut.LoginAsync(Usuario(1).Email, Password);

        var perfil = await _sut.ObtenerUsuarioActualAsync(1);

        Assert.NotNull(perfil);
        Assert.Equal("Docente", perfil.Rol);
        Assert.True(perfil.Activo);
        Assert.Equal(new PerfilDocente(501, "QA-D01", "Informática"), perfil.Docente);
        Assert.Null(perfil.Estudiante);
        Assert.Equal(DateTimeKind.Utc, perfil.UltimoAccesoUtc!.Value.Kind);
        Assert.Equal(T0.UtcDateTime, perfil.UltimoAccesoUtc);
    }

    [Theory]
    [InlineData(2, false, true)]
    [InlineData(3, false, false)]
    [InlineData(5, false, false)]
    public async Task UsuarioActual_PerfilesSegunElRol(int id, bool conDocente, bool conEstudiante)
    {
        var perfil = await _sut.ObtenerUsuarioActualAsync(id);

        Assert.NotNull(perfil);
        Assert.Equal(conDocente, perfil.Docente is not null);
        Assert.Equal(conEstudiante, perfil.Estudiante is not null);
        Assert.Null(perfil.UltimoAccesoUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(4)]   // inactivo
    [InlineData(999)] // inexistente
    public async Task UsuarioActual_InexistenteInactivoOIdInvalido_DevuelveNull(int id)
    {
        Assert.Null(await _sut.ObtenerUsuarioActualAsync(id));
    }

    // ---------- Fase 4: sello de seguridad en el token ----------

    [Theory]
    [InlineData(1, "docente01@qa.aulacheck.test")]
    [InlineData(2, "estudiante01@qa.aulacheck.test")]
    [InlineData(3, "admin@qa.aulacheck.test")]
    public async Task Login_EmiteElTokenConElSelloActualDelUsuario(int id, string email)
    {
        var resultado = await _sut.LoginAsync(email, Password);

        Assert.Equal(EstadoLogin.Exitoso, resultado.Estado);
        var datos = Assert.Single(_tokens.Emitidos);
        Assert.NotEqual(Guid.Empty, datos.SelloSeguridad);
        Assert.Equal(Usuario(id).SelloSeguridad, datos.SelloSeguridad);
    }

    [Fact]
    public async Task Login_DespuesDeRotarElSello_EmiteElSelloNuevo()
    {
        var anterior = Usuario(1).SelloSeguridad;
        Usuario(1).RotarSelloSeguridad();

        await _sut.LoginAsync("docente01@qa.aulacheck.test", Password);

        var datos = Assert.Single(_tokens.Emitidos);
        Assert.NotEqual(anterior, datos.SelloSeguridad);
        Assert.Equal(Usuario(1).SelloSeguridad, datos.SelloSeguridad);
    }

    [Fact]
    public void Constructor_ConDependenciaNula_Lanza()
    {
        var opciones = Options.Create(new AuthOptions());
        Assert.Throws<ArgumentNullException>(() => new AuthService(null!, _perfiles, _hasher, _tokens, opciones, _reloj, _logger));
        Assert.Throws<ArgumentNullException>(() => new AuthService(_repo, _perfiles, _hasher, _tokens, opciones, null!, _logger));
    }
}
