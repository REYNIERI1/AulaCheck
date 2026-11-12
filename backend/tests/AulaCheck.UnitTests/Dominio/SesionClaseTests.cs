using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Dominio;

/// <summary>Reglas de dominio de <see cref="SesionClase"/>.</summary>
public class SesionClaseTests
{
    private static readonly DateTime Inicio = new(2030, 1, 15, 14, 0, 0, DateTimeKind.Utc);

    private static SesionClase Nueva(int tolerancia = SesionClase.ToleranciaPorDefecto, decimal porcentaje = SesionClase.PorcentajeMinimoPorDefecto)
        => new(1, "Sesión", Inicio, Inicio.AddMinutes(90), tolerancia, porcentaje);

    [Fact]
    public void Constructor_ValoresPorDefecto()
    {
        var sesion = Nueva();

        Assert.Equal(EstadoSesion.Programada, sesion.Estado);
        Assert.Equal(10, sesion.ToleranciaMinutos);
        Assert.Equal(75m, sesion.PorcentajeMinimo);
        Assert.Null(sesion.InicioRealUtc);
        Assert.Null(sesion.FinRealUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-90)]
    public void Constructor_FinNoPosteriorAlInicio_Lanza(int minutos)
    {
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "Sesión", Inicio, Inicio.AddMinutes(minutos)));
    }

    /// <summary>
    /// Fase 6: la duración debe estar entre 15 y 480 minutos (ambos incluidos). Sustituye a la prueba anterior
    /// "fin un tick después se acepta", que dejó de ser válida con la regla nueva.
    /// </summary>
    [Theory]
    [InlineData(0, 14, 59, false)] // 14:59
    [InlineData(0, 15, 0, true)] // 15:00 (mínimo)
    [InlineData(0, 15, 1, true)]
    [InlineData(7, 59, 59, true)]
    [InlineData(8, 0, 0, true)] // 480:00 (máximo)
    [InlineData(8, 0, 1, false)] // 480:01
    public void Constructor_LimitesDeDuracion(int horas, int minutos, int segundos, bool valida)
    {
        var fin = Inicio.Add(new TimeSpan(horas, minutos, segundos));
        if (valida)
        {
            Assert.Equal(fin, new SesionClase(1, "Sesión", Inicio, fin).FinProgramadoUtc);
        }
        else
        {
            var ex = Assert.Throws<ArgumentException>(() => new SesionClase(1, "Sesión", Inicio, fin));
            Assert.Equal("finProgramadoUtc", ex.ParamName);
        }
    }

    [Fact]
    public void Constructor_LimitesDeDuracion_AUnTick()
    {
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "Sesión", Inicio, Inicio.AddMinutes(15).AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "Sesión", Inicio, Inicio.AddMinutes(480).AddTicks(1)));
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "Sesión", Inicio, Inicio.AddTicks(1)));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(59, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Constructor_LimitesDeTolerancia(int tolerancia, bool valida)
    {
        if (valida)
        {
            Assert.Equal(tolerancia, Nueva(tolerancia: tolerancia).ToleranciaMinutos);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => Nueva(tolerancia: tolerancia));
        }
    }

    [Theory]
    [InlineData("-0.01", false)]
    [InlineData("0", true)]
    [InlineData("74.99", true)]
    [InlineData("75", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    [InlineData("101", false)]
    public void Constructor_LimitesDePorcentaje(string texto, bool valido)
    {
        var porcentaje = decimal.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);
        if (valido)
        {
            Assert.Equal(porcentaje, Nueva(porcentaje: porcentaje).PorcentajeMinimo);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => Nueva(porcentaje: porcentaje));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_TituloVacio_Lanza(string? titulo)
    {
        Assert.Throws<ArgumentException>(() => new SesionClase(1, titulo!, Inicio, Inicio.AddMinutes(90)));
    }

    [Fact]
    public void ConfigurarReglas_ValidaRangos()
    {
        var sesion = Nueva();

        sesion.ConfigurarReglas(0, 100m);
        Assert.Equal(0, sesion.ToleranciaMinutos);
        Assert.Equal(100m, sesion.PorcentajeMinimo);

        Assert.Throws<ArgumentException>(() => sesion.ConfigurarReglas(61, 50m));
        Assert.Throws<ArgumentException>(() => sesion.ConfigurarReglas(5, 100.01m));
    }

    [Fact]
    public void CicloCompleto_Programada_EnCurso_Finalizada_Procesada()
    {
        var sesion = Nueva();

        sesion.Iniciar(Inicio.AddMinutes(2));
        Assert.Equal(EstadoSesion.EnCurso, sesion.Estado);
        Assert.Equal(Inicio.AddMinutes(2), sesion.InicioRealUtc);

        sesion.Finalizar(Inicio.AddMinutes(91));
        Assert.Equal(EstadoSesion.Finalizada, sesion.Estado);
        Assert.Equal(Inicio.AddMinutes(91), sesion.FinRealUtc);

        sesion.MarcarProcesada();
        Assert.Equal(EstadoSesion.Procesada, sesion.Estado);
    }

    [Fact]
    public void Iniciar_DosVeces_Lanza()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);

        Assert.Throws<InvalidOperationException>(() => sesion.Iniciar(Inicio.AddMinutes(1)));
    }

    [Fact]
    public void Iniciar_SesionFinalizada_Lanza()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);
        sesion.Finalizar(Inicio.AddMinutes(90));

        Assert.Throws<InvalidOperationException>(() => sesion.Iniciar(Inicio));
    }

    [Fact]
    public void Finalizar_SinIniciar_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => Nueva().Finalizar(Inicio.AddMinutes(90)));
    }

    [Fact]
    public void Finalizar_AntesDelInicioReal_LanzaYNoCambiaElEstado()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);

        Assert.Throws<ArgumentException>(() => sesion.Finalizar(Inicio.AddTicks(-1)));
        Assert.Equal(EstadoSesion.EnCurso, sesion.Estado);
        Assert.Null(sesion.FinRealUtc);
    }

    [Fact]
    public void Finalizar_EnElMismoInstanteDelInicio_SeAcepta()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);

        sesion.Finalizar(Inicio);

        Assert.Equal(EstadoSesion.Finalizada, sesion.Estado);
    }

    [Fact]
    public void Finalizar_DosVeces_Lanza()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);
        sesion.Finalizar(Inicio.AddMinutes(90));

        Assert.Throws<InvalidOperationException>(() => sesion.Finalizar(Inicio.AddMinutes(95)));
    }

    [Fact]
    public void MarcarProcesada_Programada_Lanza()
    {
        Assert.Throws<InvalidOperationException>(() => Nueva().MarcarProcesada());
    }

    [Fact]
    public void MarcarProcesada_EnCurso_Lanza()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);

        Assert.Throws<InvalidOperationException>(() => sesion.MarcarProcesada());
    }

    [Fact]
    public void MarcarProcesada_EsIdempotente()
    {
        var sesion = Nueva();
        sesion.Iniciar(Inicio);
        sesion.Finalizar(Inicio.AddMinutes(90));
        sesion.MarcarProcesada();

        sesion.MarcarProcesada();

        Assert.Equal(EstadoSesion.Procesada, sesion.Estado);
    }
}
