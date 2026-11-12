using AulaCheck.Application.Sesiones;

namespace AulaCheck.UnitTests.Sesiones;

/// <summary>
/// Fase 6: generación pura de la recurrencia (sin reloj ni base). Zona académica <c>America/Tegucigalpa</c> (UTC−6,
/// sin horario de verano) y, para la regla <c>HORA_LOCAL_INVALIDA</c>, una zona con horario de verano.
/// </summary>
public sealed class GeneradorRecurrenciaTests
{
    private static readonly TimeZoneInfo Tegucigalpa = ZonaHorariaAcademica.Resolver("America/Tegucigalpa")!;

    private static readonly DayOfWeek[] LunesMiercoles = [DayOfWeek.Monday, DayOfWeek.Wednesday];

    private static readonly DayOfWeek[] Todos = Enum.GetValues<DayOfWeek>();

    private static DateOnly D(string texto) => DateOnly.ParseExact(texto, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static DateTime Utc(int y, int m, int d, int h, int min) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    [Fact]
    public void ZonaAcademica_SeResuelve_YNoTieneHorarioDeVerano()
    {
        Assert.NotNull(Tegucigalpa);
        Assert.Equal(TimeSpan.FromHours(-6), Tegucigalpa.GetUtcOffset(new DateTime(2030, 1, 15, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TimeSpan.FromHours(-6), Tegucigalpa.GetUtcOffset(new DateTime(2030, 7, 15, 12, 0, 0, DateTimeKind.Utc)));
    }

    /// <summary>Lunes y miércoles a las 19:00 en Tegucigalpa → 01:00Z del martes y del jueves.</summary>
    [Fact]
    public void LunesYMiercoles_1900_Tegucigalpa_Son0100ZDelDiaSiguiente()
    {
        // 2030-01-07 es lunes.
        var r = GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-20"), LunesMiercoles, new TimeOnly(19, 0), 100, Tegucigalpa);

        Assert.True(r.EsCorrecto);
        Assert.Equal(
            [
                Utc(2030, 1, 8, 1, 0), // lunes 7 a las 19:00 local
                Utc(2030, 1, 10, 1, 0), // miércoles 9
                Utc(2030, 1, 15, 1, 0), // lunes 14
                Utc(2030, 1, 17, 1, 0), // miércoles 16
            ],
            r.Sesiones.Select(s => s.InicioUtc));
        Assert.All(r.Sesiones, s =>
        {
            Assert.Equal(DateTimeKind.Utc, s.InicioUtc.Kind);
            Assert.Equal(TimeSpan.FromMinutes(100), s.FinUtc - s.InicioUtc);
        });
    }

    [Fact]
    public void Orden_Cronologico_AunqueLosDiasLleguenDesordenados()
    {
        var r = GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-13"), [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Friday], new TimeOnly(8, 0), 60, Tegucigalpa);

        Assert.True(r.EsCorrecto);
        Assert.Equal([Utc(2030, 1, 7, 14, 0), Utc(2030, 1, 11, 14, 0), Utc(2030, 1, 13, 14, 0)], r.Sesiones.Select(s => s.InicioUtc));
    }

    [Theory]
    [InlineData(183, true)] // fechaFin − fechaInicio + 1 = 183 (borde, se acepta)
    [InlineData(184, false)] // 184 → 400 (RangoExcedido)
    [InlineData(1, true)] // un solo día
    public void Rango_HastaCientoOchentaYTresDias_Inclusivo(int dias, bool aceptado)
    {
        var inicio = D("2030-01-07");
        var fin = inicio.AddDays(dias - 1);

        // Un solo día de la semana para no superar el límite de 100 sesiones.
        var r = GeneradorRecurrencia.Generar(inicio, fin, [DayOfWeek.Monday], new TimeOnly(19, 0), 60, Tegucigalpa);

        Assert.Equal(aceptado ? ErrorRecurrencia.Ninguno : ErrorRecurrencia.RangoExcedido, r.Error);
        if (aceptado)
        {
            Assert.Equal((dias + 6) / 7, r.Sesiones.Count);
        }
        else
        {
            Assert.Empty(r.Sesiones);
        }
    }

    [Theory]
    [InlineData(99, ErrorRecurrencia.Ninguno)]
    [InlineData(100, ErrorRecurrencia.Ninguno)] // borde: exactamente 100 sesiones
    [InlineData(101, ErrorRecurrencia.LimiteExcedido)] // 101 → 422 LIMITE_RECURRENCIA
    [InlineData(183, ErrorRecurrencia.LimiteExcedido)]
    public void Limite_CienSesiones(int diasConTodosLosDias, ErrorRecurrencia esperado)
    {
        var inicio = D("2030-01-07");
        var r = GeneradorRecurrencia.Generar(inicio, inicio.AddDays(diasConTodosLosDias - 1), Todos, new TimeOnly(7, 0), 15, Tegucigalpa);

        Assert.Equal(esperado, r.Error);
        if (esperado == ErrorRecurrencia.Ninguno)
        {
            Assert.Equal(diasConTodosLosDias, r.Sesiones.Count);
        }
    }

    [Fact]
    public void CeroSesiones_SinDiasQueCaiganEnElRango_EsSinSesiones()
    {
        // Lunes 7 y martes 8: ningún domingo.
        var r = GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), [DayOfWeek.Sunday], new TimeOnly(19, 0), 60, Tegucigalpa);

        Assert.Equal(ErrorRecurrencia.SinSesiones, r.Error);
        Assert.Empty(r.Sesiones);
    }

    [Fact]
    public void RangoInvertido_SinDias_YDuracionInvalida()
    {
        Assert.Equal(ErrorRecurrencia.RangoInvertido, GeneradorRecurrencia.Generar(D("2030-01-08"), D("2030-01-07"), LunesMiercoles, new TimeOnly(19, 0), 60, Tegucigalpa).Error);
        Assert.Equal(ErrorRecurrencia.SinDias, GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), [], new TimeOnly(19, 0), 60, Tegucigalpa).Error);
        Assert.Equal(ErrorRecurrencia.DuracionInvalida, GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), LunesMiercoles, new TimeOnly(19, 0), 14, Tegucigalpa).Error);
        Assert.Equal(ErrorRecurrencia.DuracionInvalida, GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), LunesMiercoles, new TimeOnly(19, 0), 481, Tegucigalpa).Error);
        Assert.True(GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), LunesMiercoles, new TimeOnly(19, 0), 15, Tegucigalpa).EsCorrecto);
        Assert.True(GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-08"), LunesMiercoles, new TimeOnly(19, 0), 480, Tegucigalpa).EsCorrecto);
    }

    [Fact]
    public void HoraCercaDeMedianoche_CruzaElDiaUtc()
    {
        var r = GeneradorRecurrencia.Generar(D("2030-01-07"), D("2030-01-07"), [DayOfWeek.Monday], new TimeOnly(23, 59), 480, Tegucigalpa);

        var s = Assert.Single(r.Sesiones);
        Assert.Equal(Utc(2030, 1, 8, 5, 59), s.InicioUtc);
        Assert.Equal(Utc(2030, 1, 8, 13, 59), s.FinUtc);
    }

    /// <summary>
    /// Honduras no tiene horario de verano, pero la regla <c>HORA_LOCAL_INVALIDA</c> queda definida: con una zona que
    /// sí lo tiene, la hora inexistente (salto) y la ambigua (repetida) se rechazan indicando la fecha.
    /// </summary>
    [Theory]
    [InlineData("2030-03-10", 2, 30, "2030-03-10")] // EE. UU.: 02:30 no existe el 10 de marzo de 2030
    [InlineData("2030-11-03", 1, 30, "2030-11-03")] // EE. UU.: 01:30 se repite el 3 de noviembre de 2030
    public void HoraLocalInexistenteOAmbigua_EsHoraLocalInvalida(string fecha, int hora, int minuto, string fechaInvalida)
    {
        var zona = ZonaHorariaAcademica.Resolver("America/New_York");
        Assert.NotNull(zona);
        var dia = D(fecha);

        // Rango de una semana que contiene la fecha conflictiva: falla toda la recurrencia.
        var r = GeneradorRecurrencia.Generar(dia.AddDays(-7), dia, [dia.DayOfWeek], new TimeOnly(hora, minuto), 60, zona);

        Assert.Equal(ErrorRecurrencia.HoraLocalInvalida, r.Error);
        Assert.Equal(D(fechaInvalida), r.FechaInvalida);
        Assert.Empty(r.Sesiones);
        Assert.Null(GeneradorRecurrencia.ALocalUtc(dia, new TimeOnly(hora, minuto), zona));
    }

    [Fact]
    public void DiasSemana_SoloNombresExactosSinTilde()
    {
        Assert.Equal(DayOfWeek.Monday, DiasSemana.Convertir("Lunes"));
        Assert.Equal(DayOfWeek.Wednesday, DiasSemana.Convertir("Miercoles"));
        Assert.Equal(DayOfWeek.Saturday, DiasSemana.Convertir("Sabado"));
        Assert.Equal(DayOfWeek.Sunday, DiasSemana.Convertir("Domingo"));
        foreach (var invalido in new[] { "lunes", "LUNES", "Miércoles", "Sábado", " Lunes", "Lunes ", "Monday", string.Empty, null })
        {
            Assert.Null(DiasSemana.Convertir(invalido));
        }

        Assert.Equal(["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"], DiasSemana.Nombres);
    }
}
