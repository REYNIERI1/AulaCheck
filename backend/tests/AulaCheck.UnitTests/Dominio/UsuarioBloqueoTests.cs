using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Dominio;

/// <summary>Reglas de bloqueo de <see cref="Usuario"/>: contador, bloqueo, vencimiento y acceso exitoso.</summary>
public sealed class UsuarioBloqueoTests
{
    private static readonly DateTime T0 = new(2026, 11, 11, 18, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Quince = TimeSpan.FromMinutes(15);

    private static Usuario NuevoUsuario() => new("qa@qa.aulacheck.test", "hash", "[QA] Usuario", RolUsuario.Estudiante, T0);

    [Fact]
    public void UsuarioNuevo_SinIntentosNiBloqueo()
    {
        var u = NuevoUsuario();

        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Null(u.UltimoAccesoUtc);
        Assert.True(u.Activo);
        Assert.False(u.EstaBloqueado(T0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void RegistrarIntentoFallido_BloqueaJustoAlLlegarAlMaximo(int max)
    {
        var u = NuevoUsuario();

        for (var i = 1; i < max; i++)
        {
            Assert.False(u.RegistrarIntentoFallido(T0, max, Quince));
            Assert.Equal(i, u.IntentosFallidosConsecutivos);
            Assert.False(u.EstaBloqueado(T0));
        }

        Assert.True(u.RegistrarIntentoFallido(T0, max, Quince));
        Assert.Equal(0, u.IntentosFallidosConsecutivos); // se reinicia al bloquear
        Assert.Equal(T0 + Quince, u.BloqueadoHastaUtc);
    }

    [Theory]
    [InlineData(0, true)]                 // en el instante del bloqueo
    [InlineData(899_999, true)]           // 1 ms antes del vencimiento
    [InlineData(900_000, false)]          // exactamente en BloqueadoHastaUtc: ya no está bloqueado
    [InlineData(900_001, false)]
    public void EstaBloqueado_LimiteDelVencimiento(int milisegundos, bool bloqueado)
    {
        var u = NuevoUsuario();
        for (var i = 0; i < 5; i++)
        {
            u.RegistrarIntentoFallido(T0, 5, Quince);
        }

        Assert.Equal(bloqueado, u.EstaBloqueado(T0.AddMilliseconds(milisegundos)));
    }

    [Fact]
    public void RegistrarIntentoFallido_ConBloqueoVencido_LoLimpiaYEmpiezaUnConteoNuevo()
    {
        var u = NuevoUsuario();
        for (var i = 0; i < 5; i++)
        {
            u.RegistrarIntentoFallido(T0, 5, Quince);
        }

        var despues = T0 + Quince;
        Assert.False(u.RegistrarIntentoFallido(despues, 5, Quince));

        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Equal(1, u.IntentosFallidosConsecutivos);
    }

    [Fact]
    public void RegistrarIntentoFallido_DespuesDeUnBloqueoVencido_PuedeVolverABloquear()
    {
        var u = NuevoUsuario();
        for (var i = 0; i < 5; i++)
        {
            u.RegistrarIntentoFallido(T0, 5, Quince);
        }

        var t1 = T0.AddHours(1);
        for (var i = 0; i < 4; i++)
        {
            Assert.False(u.RegistrarIntentoFallido(t1, 5, Quince));
        }

        Assert.True(u.RegistrarIntentoFallido(t1, 5, Quince));
        Assert.Equal(t1 + Quince, u.BloqueadoHastaUtc);
    }

    [Fact]
    public void RegistrarAccesoExitoso_ReiniciaContadorLimpiaBloqueoYActualizaUltimoAcceso()
    {
        var u = NuevoUsuario();
        u.RegistrarIntentoFallido(T0, 5, Quince);
        u.RegistrarIntentoFallido(T0, 5, Quince);
        var t1 = T0.AddMinutes(3);

        u.RegistrarAccesoExitoso(t1);

        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
        Assert.Equal(t1, u.UltimoAccesoUtc);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(-1, 15)]
    [InlineData(5, 0)]
    [InlineData(5, -1)]
    public void RegistrarIntentoFallido_ConfiguracionNoPositiva_LanzaSinCambiarElEstado(int max, int minutos)
    {
        var u = NuevoUsuario();

        Assert.Throws<ArgumentException>(() => u.RegistrarIntentoFallido(T0, max, TimeSpan.FromMinutes(minutos)));
        Assert.Equal(0, u.IntentosFallidosConsecutivos);
        Assert.Null(u.BloqueadoHastaUtc);
    }

    [Fact]
    public void ActivarYDesactivar()
    {
        var u = NuevoUsuario();

        u.Desactivar();
        Assert.False(u.Activo);
        u.Activar();
        Assert.True(u.Activo);
    }

    [Theory]
    [InlineData(RolUsuario.Docente)]
    [InlineData(RolUsuario.Estudiante)]
    [InlineData(RolUsuario.Administrador)]
    public void Constructor_AceptaLosTresRoles(RolUsuario rol)
    {
        var u = new Usuario("QA@QA.AulaCheck.Test", "hash", "[QA] U", rol, T0);

        Assert.Equal(rol, u.Rol);
        Assert.Equal("qa@qa.aulacheck.test", u.Email);
    }

    [Fact]
    public void Constructor_RolNoDefinido_Lanza()
    {
        Assert.ThrowsAny<ArgumentException>(() => new Usuario("qa@qa.aulacheck.test", "hash", "[QA] U", (RolUsuario)4, T0));
    }
}
