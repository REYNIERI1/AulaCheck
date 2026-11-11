using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Dominio;

/// <summary>Reglas de dominio de <see cref="Participacion"/>.</summary>
public class ParticipacionTests
{
    private static readonly DateTime Entrada = new(2030, 1, 15, 14, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_SinSalida_SigueConectado()
    {
        var p = new Participacion(1, 2, Entrada);

        Assert.True(p.SigueConectado);
        Assert.Null(p.SalidaUtc);
    }

    [Fact]
    public void RegistrarSalida_Posterior_CierraElIntervalo()
    {
        var p = new Participacion(1, 2, Entrada);

        p.RegistrarSalida(Entrada.AddMinutes(30));

        Assert.False(p.SigueConectado);
        Assert.Equal(Entrada.AddMinutes(30), p.SalidaUtc);
    }

    [Fact]
    public void RegistrarSalida_IgualALaEntrada_SeAcepta()
    {
        var p = new Participacion(1, 2, Entrada);

        p.RegistrarSalida(Entrada);

        Assert.Equal(Entrada, p.SalidaUtc);
    }

    [Fact]
    public void RegistrarSalida_AnteriorALaEntrada_LanzaYNoCambia()
    {
        var p = new Participacion(1, 2, Entrada);

        Assert.Throws<ArgumentException>(() => p.RegistrarSalida(Entrada.AddTicks(-1)));
        Assert.True(p.SigueConectado);
    }

    [Fact]
    public void Constructor_ConSalidaAnterior_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new Participacion(1, 2, Entrada, Entrada.AddMinutes(-1)));
    }

    [Fact]
    public void Constructor_ConSalidaValida_QuedaCerrada()
    {
        var p = new Participacion(1, 2, Entrada, Entrada.AddMinutes(10));

        Assert.False(p.SigueConectado);
    }
}

/// <summary>Reglas de dominio de <see cref="Asistencia"/>, en especial el ajuste manual.</summary>
public class AsistenciaTests
{
    private static readonly DateTime Calculo = new(2030, 1, 15, 15, 31, 0, DateTimeKind.Utc);

    private static Asistencia Nueva(EstadoAsistencia estado = EstadoAsistencia.Ausente)
        => new(1, 2, estado, null, null, 0m, 0m, 0, Calculo);

    [Fact]
    public void Constructor_NoEsAjusteManualNiTieneAjustes()
    {
        var a = Nueva();

        Assert.False(a.EsAjusteManual);
        Assert.Empty(a.Ajustes);
    }

    [Theory]
    [InlineData("-0.01", "0")]
    [InlineData("0", "100.01")]
    [InlineData("0", "-1")]
    public void Constructor_MinutosOPorcentajeFueraDeRango_Lanza(string minutos, string porcentaje)
    {
        var m = decimal.Parse(minutos, System.Globalization.CultureInfo.InvariantCulture);
        var p = decimal.Parse(porcentaje, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Throws<ArgumentException>(() => new Asistencia(1, 2, EstadoAsistencia.Presente, null, null, m, p, 0, Calculo));
    }

    [Fact]
    public void Constructor_ReconexionesNegativas_Lanza()
    {
        Assert.Throws<ArgumentException>(() => new Asistencia(1, 2, EstadoAsistencia.Presente, null, null, 0m, 0m, -1, Calculo));
    }

    [Fact]
    public void AjustarManualmente_CreaAjusteYMarcaEsAjusteManual()
    {
        var a = Nueva(EstadoAsistencia.Ausente);
        var fecha = Calculo.AddHours(1);

        var ajuste = a.AjustarManualmente(EstadoAsistencia.Justificado, "  Constancia médica  ", 7, fecha);

        Assert.Equal(EstadoAsistencia.Justificado, a.Estado);
        Assert.True(a.EsAjusteManual);
        Assert.Same(ajuste, Assert.Single(a.Ajustes));
        Assert.Equal(EstadoAsistencia.Ausente, ajuste.EstadoAnterior);
        Assert.Equal(EstadoAsistencia.Justificado, ajuste.EstadoNuevo);
        Assert.Equal("Constancia médica", ajuste.Motivo);
        Assert.Equal(7, ajuste.UsuarioId);
        Assert.Equal(fecha, ajuste.FechaUtc);
        Assert.Same(a, ajuste.Asistencia);
    }

    [Fact]
    public void AjustarManualmente_SinFecha_UsaLaHoraActualUtc()
    {
        var a = Nueva();
        var antes = DateTime.UtcNow;

        var ajuste = a.AjustarManualmente(EstadoAsistencia.Presente, "Error de conexión", 1);

        Assert.InRange(ajuste.FechaUtc, antes, DateTime.UtcNow);
    }

    [Fact]
    public void AjustarManualmente_VariosAjustes_ConservaElHistorial()
    {
        var a = Nueva(EstadoAsistencia.Ausente);

        a.AjustarManualmente(EstadoAsistencia.Tarde, "Llegó con retraso", 1, Calculo);
        a.AjustarManualmente(EstadoAsistencia.Presente, "Revisión", 1, Calculo.AddMinutes(1));

        Assert.Equal(2, a.Ajustes.Count);
        var ultimo = a.Ajustes.Last();
        Assert.Equal(EstadoAsistencia.Tarde, ultimo.EstadoAnterior);
        Assert.Equal(EstadoAsistencia.Presente, ultimo.EstadoNuevo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AjustarManualmente_SinMotivo_LanzaYNoCambia(string? motivo)
    {
        var a = Nueva(EstadoAsistencia.Ausente);

        Assert.Throws<ArgumentException>(() => a.AjustarManualmente(EstadoAsistencia.Presente, motivo!, 1));
        Assert.Equal(EstadoAsistencia.Ausente, a.Estado);
        Assert.False(a.EsAjusteManual);
        Assert.Empty(a.Ajustes);
    }

    [Fact]
    public void AjustarManualmente_MotivoDe500_SeAceptaY501_Lanza()
    {
        var a = Nueva();
        a.AjustarManualmente(EstadoAsistencia.Presente, new string('x', 500), 1);

        Assert.Throws<ArgumentException>(() => a.AjustarManualmente(EstadoAsistencia.Tarde, new string('x', 501), 1));
    }

    [Fact]
    public void AjustarManualmente_MismoEstado_Lanza()
    {
        var a = Nueva(EstadoAsistencia.Presente);

        Assert.Throws<ArgumentException>(() => a.AjustarManualmente(EstadoAsistencia.Presente, "Sin cambio", 1));
        Assert.False(a.EsAjusteManual);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void AjustarManualmente_UsuarioInvalido_Lanza(int usuarioId)
    {
        var a = Nueva();

        Assert.Throws<ArgumentException>(() => a.AjustarManualmente(EstadoAsistencia.Presente, "Motivo", usuarioId));
        Assert.Empty(a.Ajustes);
    }

    [Fact]
    public void AjustarManualmente_EstadoNoDefinido_Lanza()
    {
        var a = Nueva();

        Assert.Throws<ArgumentException>(() => a.AjustarManualmente((EstadoAsistencia)99, "Motivo", 1));
    }
}
