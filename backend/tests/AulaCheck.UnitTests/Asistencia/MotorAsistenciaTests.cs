using AulaCheck.Application.Asistencia;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Fase8;

/// <summary>
/// Fase 8: <see cref="MotorAsistencia"/> (función pura) y <see cref="ExplicacionAsistencia"/>, con casos tabulados:
/// bordes de tolerancia y porcentaje, orden Ausente → Tarde → Presente, uniones, recorte, abiertos, sin conexión,
/// duración 0, redondeo y reconexiones.
/// </summary>
public sealed class MotorAsistenciaTests
{
    private static readonly DateTime I = new(2031, 5, 5, 14, 0, 0, DateTimeKind.Utc);

    /// <summary>Sesión de 100 min, tolerancia 10 y 75 %.</summary>
    private static ParametrosMotor P(int minutos = 100, int tolerancia = 10, decimal porcentaje = 75m) => new(I, I.AddMinutes(minutos), tolerancia, porcentaje);

    private static IntervaloConexion C(int e, double desde, double? hasta) => new(e, I.AddMinutes(desde), hasta is null ? null : I.AddMinutes(hasta.Value));

    private static CalculoAsistencia Uno(ParametrosMotor p, params IntervaloConexion[] cs) => Assert.Single(MotorAsistencia.Calcular(p, [1], cs).Filas);

    [Theory]
    [InlineData(10.0, 0, EstadoAsistencia.Presente, "CUMPLE")] // llega exactamente en el límite de tolerancia
    [InlineData(10.0, 1, EstadoAsistencia.Tarde, "LLEGADA_TARDIA")] // +1 tick
    [InlineData(0.0, 0, EstadoAsistencia.Presente, "CUMPLE")]
    public void Tolerancia_BordeExacto(double llegada, long ticksExtra, EstadoAsistencia estado, string codigo)
    {
        var entrada = I.AddMinutes(llegada).AddTicks(ticksExtra);
        var f = Uno(P(), new IntervaloConexion(1, entrada, I.AddMinutes(100)));
        Assert.Equal((estado, codigo), (f.Estado, f.CodigoExplicacion));
    }

    [Theory]
    [InlineData(75.0, EstadoAsistencia.Presente)] // exactamente el mínimo: no es Ausente
    [InlineData(74.99, EstadoAsistencia.Ausente)] // −0,01
    [InlineData(100.0, EstadoAsistencia.Presente)]
    public void Porcentaje_BordeExacto(double minutos, EstadoAsistencia estado)
    {
        var f = Uno(P(), C(1, 0, minutos));
        Assert.Equal((decimal)minutos, f.PorcentajeConexion);
        Assert.Equal(estado, f.Estado);
        Assert.Equal(estado == EstadoAsistencia.Ausente ? "PORCENTAJE_INSUFICIENTE" : "CUMPLE", f.CodigoExplicacion);
    }

    [Fact]
    public void Orden_AusenteAntesQueTarde_TardeAntesQuePresente()
    {
        // Llega tarde (min 20) Y no alcanza el mínimo (50 %): Ausente.
        Assert.Equal(EstadoAsistencia.Ausente, Uno(P(), C(1, 20, 70)).Estado);

        // Llega tarde y alcanza el mínimo (80 %): Tarde.
        Assert.Equal(EstadoAsistencia.Tarde, Uno(P(), C(1, 20, 100)).Estado);
    }

    [Fact]
    public void Solapados_Contiguos_YDuplicados_NoDuplicanMinutos()
    {
        var f = Uno(P(), C(1, 0, 30), C(1, 20, 50), C(1, 50, 60), C(1, 0, 30), C(1, 80, 90));
        Assert.Equal(70m, f.MinutosConectado); // [0-60] + [80-90]
        Assert.Equal(70m, f.PorcentajeConexion);
        Assert.Equal(1, f.NumeroReconexiones);
        Assert.Equal((I, I.AddMinutes(90)), (f.PrimeraEntradaUtc!.Value, f.UltimaSalidaUtc!.Value));
    }

    [Fact]
    public void Recorte_ALaVentanaReal_YAbiertoSeCierraEnFinReal()
    {
        var f = Uno(P(), C(1, -30, 40), C(1, 90, null), C(1, 120, 150));
        Assert.Equal(50m, f.MinutosConectado); // [0-40] + [90-100]; [120-150] queda fuera
        Assert.Equal((I, I.AddMinutes(100)), (f.PrimeraEntradaUtc!.Value, f.UltimaSalidaUtc!.Value)); // ya recortadas
        Assert.Equal(1, f.NumeroReconexiones);
    }

    [Fact]
    public void SinConexion_YSoloFueraDeLaVentana_SonAusenteCon0()
    {
        var r = MotorAsistencia.Calcular(P(), [1, 2], [C(2, 150, 160), C(2, -10, 0)]);
        Assert.All(r.Filas, f =>
        {
            Assert.Equal((EstadoAsistencia.Ausente, 0m, 0m, 0, "SIN_CONEXION"), (f.Estado, f.PorcentajeConexion, f.MinutosConectado, f.NumeroReconexiones, f.CodigoExplicacion));
            Assert.Null(f.PrimeraEntradaUtc);
            Assert.Null(f.UltimaSalidaUtc);
        });
    }

    [Fact]
    public void Universo_MatriculadosSinConexion_MasConParticipacionesSinMatricula()
    {
        var r = MotorAsistencia.Calcular(P(), [3, 1], [C(9, 0, 100)]); // 9: retirado con participaciones
        Assert.Equal([1, 3, 9], r.Filas.Select(f => f.EstudianteId));
        Assert.Equal(EstadoAsistencia.Presente, r.Filas.Single(f => f.EstudianteId == 9).Estado);
    }

    [Fact]
    public void DuracionCero_TodosAusentes_SesionSinDuracion()
    {
        var r = MotorAsistencia.Calcular(P(minutos: 0), [1], [C(1, 0, 0), C(2, -5, 5)]);
        Assert.Equal(0m, r.DuracionMinutos);
        Assert.All(r.Filas, f => Assert.Equal((EstadoAsistencia.Ausente, 0m, "SESION_SIN_DURACION"), (f.Estado, f.PorcentajeConexion, f.CodigoExplicacion)));
        Assert.Equal(2, r.Filas.Count);
    }

    [Fact]
    public void Redondeo_ADosDecimales()
    {
        // 2 de 3 min = 66,666… % → 66,67; 0,5 s = 0,00833 min → 0,01.
        var f = Uno(P(minutos: 3, porcentaje: 0m), new IntervaloConexion(1, I, I.AddMinutes(2)));
        Assert.Equal(66.67m, f.PorcentajeConexion);
        Assert.Equal(2m, f.MinutosConectado);
        var g = Uno(P(), new IntervaloConexion(1, I, I.AddSeconds(0.5)));
        Assert.Equal(0.01m, g.MinutosConectado);
        Assert.Equal(0.01m, g.PorcentajeConexion); // 0,5 s de 100 min = 0,00833 % → 0,01
        Assert.Equal(EstadoAsistencia.Ausente, g.Estado);
    }

    [Fact]
    public void ParametrosDeLaSesion_NoLosPredeterminados()
    {
        // Con tolerancia 0 y mínimo 90 de la sesión, llegar al minuto 1 con 95 % es Tarde.
        Assert.Equal(EstadoAsistencia.Tarde, Uno(P(tolerancia: 0, porcentaje: 90m), C(1, 1, 96)).Estado);
        Assert.Equal(EstadoAsistencia.Ausente, Uno(P(tolerancia: 0, porcentaje: 96m), C(1, 1, 96)).Estado);
        Assert.Equal(EstadoAsistencia.Presente, Uno(P(tolerancia: 60, porcentaje: 0m), C(1, 59, 60)).Estado);
    }

    [Fact]
    public void Entradas_Invalidas_Lanzan()
    {
        Assert.Throws<ArgumentException>(() => MotorAsistencia.Calcular(new ParametrosMotor(I, I.AddMinutes(-1), 10, 75m), [], []));
        Assert.Throws<ArgumentException>(() => MotorAsistencia.Calcular(P(), [], [C(1, 10, 5)]));
    }

    // ---------- Explicaciones (coma decimal, 2 decimales)

    [Fact]
    public void Explicaciones_TextosConCifras()
    {
        var p = P();
        Assert.Equal(
            new Explicacion("PORCENTAJE_INSUFICIENTE", "Conexión del 68,00 % (mínimo 75,00 %): 68,00 de 100,00 min."),
            ExplicacionAsistencia.Generar(p, new ValoresExplicacion(EstadoAsistencia.Ausente, false, I, 68m, 68m)));
        Assert.Equal(
            "Llegó 12,50 min después del inicio (tolerancia 10 min). Conexión del 87,50 % (mínimo 75,00 %): 87,50 de 100,00 min.",
            ExplicacionAsistencia.Generar(p, new ValoresExplicacion(EstadoAsistencia.Tarde, false, I.AddMinutes(12.5), 87.5m, 87.5m)).Texto);
        Assert.Equal("SIN_CONEXION", ExplicacionAsistencia.Generar(p, new ValoresExplicacion(EstadoAsistencia.Ausente, false, null, 0m, 0m)).Codigo);
        Assert.Equal("SESION_SIN_DURACION", ExplicacionAsistencia.Generar(P(minutos: 0), new ValoresExplicacion(EstadoAsistencia.Ausente, false, null, 0m, 0m)).Codigo);

        var manual = ExplicacionAsistencia.Generar(p, new ValoresExplicacion(EstadoAsistencia.Justificado, true, null, 0m, 0m));
        Assert.Equal("AJUSTE_MANUAL", manual.Codigo);
        Assert.StartsWith("Estado ajustado manualmente a Justificado. Cálculo automático: Ausente (SIN_CONEXION).", manual.Texto, StringComparison.Ordinal);
    }
}
