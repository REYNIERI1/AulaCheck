using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Dominio;

/// <summary>
/// Fase 4 (parte A), dominio: sello de seguridad de <see cref="Usuario"/> y validaciones de <see cref="TokenRevocado"/>.
/// </summary>
public sealed class SesionesDominioTests
{
    private static readonly DateTime T0 = new(2026, 11, 11, 18, 0, 0, DateTimeKind.Utc);

    private static Usuario NuevoUsuario() => new("qa@qa.aulacheck.test", "hash", "[QA] Usuario", RolUsuario.Estudiante, T0);

    // ---------- Usuario.SelloSeguridad ----------

    [Fact]
    public void UsuarioNuevo_TieneUnSelloDistintoDeGuidEmpty()
    {
        Assert.NotEqual(Guid.Empty, NuevoUsuario().SelloSeguridad);
    }

    [Fact]
    public void DosUsuariosNuevos_TienenSellosDistintos()
    {
        var sellos = Enumerable.Range(0, 100).Select(_ => NuevoUsuario().SelloSeguridad).ToList();

        Assert.Equal(100, sellos.Distinct().Count());
    }

    [Fact]
    public void RotarSelloSeguridad_CambiaElSelloYNuncaEsGuidEmpty()
    {
        var u = NuevoUsuario();
        var vistos = new HashSet<Guid> { u.SelloSeguridad };

        for (var i = 0; i < 50; i++)
        {
            u.RotarSelloSeguridad();
            Assert.NotEqual(Guid.Empty, u.SelloSeguridad);
            Assert.True(vistos.Add(u.SelloSeguridad), "La rotación repitió un sello anterior.");
        }
    }

    [Fact]
    public void RotarSelloSeguridad_NoCambiaNadaMas()
    {
        var u = NuevoUsuario();
        u.RegistrarAccesoExitoso(T0);
        var antes = (u.Email, u.PasswordHash, u.NombreCompleto, u.Rol, u.Activo, u.UltimoAccesoUtc, u.BloqueadoHastaUtc, u.IntentosFallidosConsecutivos, u.CreadoEnUtc);

        u.RotarSelloSeguridad();

        Assert.Equal(antes, (u.Email, u.PasswordHash, u.NombreCompleto, u.Rol, u.Activo, u.UltimoAccesoUtc, u.BloqueadoHastaUtc, u.IntentosFallidosConsecutivos, u.CreadoEnUtc));
    }

    [Fact]
    public void DesactivarYActivar_NoRotanElSello()
    {
        // Contrato: al reactivar, los tokens emitidos antes vuelven a servir (el sello no cambió).
        var u = NuevoUsuario();
        var sello = u.SelloSeguridad;

        u.Desactivar();
        Assert.Equal(sello, u.SelloSeguridad);
        u.Activar();
        Assert.Equal(sello, u.SelloSeguridad);
    }

    // ---------- TokenRevocado ----------

    [Fact]
    public void TokenRevocado_Valido_ConservaLosDatos()
    {
        var exp = T0.AddHours(1);
        var t = new TokenRevocado("abc123", 5, exp, T0);

        Assert.Equal("abc123", t.Jti);
        Assert.Equal(5, t.UsuarioId);
        Assert.Equal(exp, t.ExpiraEnUtc);
        Assert.Equal(T0, t.RevocadoEnUtc);
        Assert.Equal(0, t.Id);
    }

    [Fact]
    public void TokenRevocado_JtiDe64Caracteres_EsValido()
    {
        var jti = new string('a', TokenRevocado.JtiMaxLength);

        Assert.Equal(jti, new TokenRevocado(jti, 1, T0, T0).Jti);
        Assert.Equal(64, TokenRevocado.JtiMaxLength);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void TokenRevocado_JtiVacio_Lanza(string? jti)
    {
        var ex = Assert.Throws<ArgumentException>(() => new TokenRevocado(jti!, 1, T0, T0));
        Assert.Equal("jti", ex.ParamName);
    }

    [Fact]
    public void TokenRevocado_JtiDe65Caracteres_Lanza()
    {
        var ex = Assert.Throws<ArgumentException>(() => new TokenRevocado(new string('a', 65), 1, T0, T0));
        Assert.Equal("jti", ex.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void TokenRevocado_UsuarioNoPositivo_Lanza(int usuarioId)
    {
        var ex = Assert.Throws<ArgumentException>(() => new TokenRevocado("abc", usuarioId, T0, T0));
        Assert.Equal("usuarioId", ex.ParamName);
    }

    [Fact]
    public void TokenRevocado_RecortaLosEspaciosDelJti()
    {
        // Observación O-3 (docs/qa/fase-4a-resultados.md): el jti se guarda recortado, pero la validación de sesión
        // busca el jti tal como viene en el token. Los jti que emite la API son hexadecimales sin espacios.
        Assert.Equal("abc", new TokenRevocado("  abc  ", 1, T0, T0).Jti);
    }

    [Fact]
    public void TokenRevocado_EstaVencido_EsEstricto()
    {
        var t = new TokenRevocado("abc", 1, T0, T0.AddMinutes(-10));

        Assert.False(t.EstaVencido(T0.AddTicks(-1)));
        Assert.False(t.EstaVencido(T0));          // en el instante exacto de exp todavía no está vencido
        Assert.True(t.EstaVencido(T0.AddTicks(1)));
    }
}
