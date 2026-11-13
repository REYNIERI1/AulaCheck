using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Zoom;

/// <summary>
/// Fase 7: clases puras de la ingesta (casos tabulados): clave de idempotencia, clasificador de la ventana (márgenes en
/// sus bordes), constructor de intervalos (reconexiones, dispositivos, desorden, salida sin entrada, cierres) y
/// conciliador de participaciones.
/// </summary>
public sealed class ZoomPurasTests
{
    private static readonly DateTime I = new(2031, 4, 7, 14, 0, 0, DateTimeKind.Utc); // InicioReal
    private static readonly DateTime F = I.AddMinutes(90); // FinReal
    private static readonly OpcionesVentanaEventos Opciones = new(60, 15);

    private static DateTime M(double minutos) => I.AddMinutes(minutos);

    // =====================================================================================================
    // Clave de idempotencia
    // =====================================================================================================

    [Fact]
    public void Clave_FormatoDelContrato_TruncaAlSegundo_YDistingueTipo()
    {
        var t = new DateTime(2031, 4, 7, 14, 5, 0, 300, DateTimeKind.Utc);
        Assert.Equal("ZoomSimulator:R-1:SIM-P-0001:Ingreso:20310407T140500Z", ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "SIM-P-0001", TipoEventoParticipante.Ingreso, t));
        Assert.Equal(
            ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "P", TipoEventoParticipante.Ingreso, t),
            ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "P", TipoEventoParticipante.Ingreso, t.AddMilliseconds(699))); // mismo segundo
        Assert.NotEqual(
            ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "P", TipoEventoParticipante.Ingreso, t),
            ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "P", TipoEventoParticipante.Salida, t));
        Assert.EndsWith(":Salida:20310407T140501Z", ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R-1", "P", TipoEventoParticipante.Salida, t.AddMilliseconds(700)), StringComparison.Ordinal);

        // Desfase: la clave se calcula en UTC.
        var local = new DateTimeOffset(2031, 4, 7, 8, 5, 0, TimeSpan.FromHours(-6)).UtcDateTime;
        Assert.EndsWith("20310407T140500Z", ClaveIdempotenciaZoom.Crear("ZoomSimulator", "R", "P", TipoEventoParticipante.Ingreso, local), StringComparison.Ordinal);
    }

    /// <summary>D7-1 (corregido): ningún componente de la clave puede contener el separador ':'.</summary>
    [Theory]
    [InlineData("Zoom:Simulator", "R", "P")]
    [InlineData("ZoomSimulator", "R:X", "P")]
    [InlineData("ZoomSimulator", "R", "X:P")]
    public void Clave_ComponenteConDosPuntos_Lanza(string proveedor, string reunion, string participante)
    {
        Assert.Throws<ArgumentException>(() => ClaveIdempotenciaZoom.Crear(proveedor, reunion, participante, TipoEventoParticipante.Ingreso, I));
    }

    [Fact]
    public void Clave_ConIdsDe64_CabeEn200()
    {
        var id = new string('a', 64);
        var clave = ClaveIdempotenciaZoom.Crear(new string('Z', 30), id, id, TipoEventoParticipante.Ingreso, I);
        Assert.True(clave.Length <= ClaveIdempotenciaZoom.LongitudMaxima, $"{clave.Length}");
        Assert.True(ClaveIdempotenciaZoom.Cabe(new string('Z', 30), id, id, TipoEventoParticipante.Ingreso));
        Assert.Equal(TipoEventoParticipante.Ingreso, ClaveIdempotenciaZoom.ATipoParticipante(TipoEventoReunion.ParticipantJoined));
        Assert.Equal(TipoEventoParticipante.Salida, ClaveIdempotenciaZoom.ATipoParticipante(TipoEventoReunion.ParticipantLeft));
    }

    [Theory]
    [InlineData("A", true)]
    [InlineData("SIM-P-0001", true)]
    [InlineData("a.b_c-E9", true)]
    [InlineData("a.b_c:d-E9", false)] // D7-1: sin dos puntos
    [InlineData(":", false)]
    [InlineData("", false)]
    [InlineData("con espacio", false)]
    [InlineData("ñandú", false)]
    [InlineData("a/b", false)]
    [InlineData("abc\n", false)] // \z: un salto de línea final no pasa
    public void IdExterno_Regex(string valor, bool valido)
    {
        Assert.Equal(valido, CodigosZoom.IdExternoValido(valor));
    }

    [Fact]
    public void IdExterno_64Si_65No()
    {
        Assert.True(CodigosZoom.IdExternoValido(new string('x', 64)));
        Assert.False(CodigosZoom.IdExternoValido(new string('x', 65)));
        Assert.False(CodigosZoom.IdExternoValido(null));
        Assert.Equal("AulaCheck:Zoom:Sesion:9", CodigosZoom.RecursoBloqueo(9));
    }

    // =====================================================================================================
    // Clasificador de la ventana
    // =====================================================================================================

    [Theory]
    [InlineData(EstadoSesion.Programada, 0, AdmisionLote.SesionNoActiva)]
    [InlineData(EstadoSesion.Cancelada, 0, AdmisionLote.SesionNoActiva)]
    [InlineData(EstadoSesion.EnCurso, 0, AdmisionLote.Admitido)]
    [InlineData(EstadoSesion.Finalizada, 0, AdmisionLote.Admitido)]
    [InlineData(EstadoSesion.Finalizada, 15 * 60, AdmisionLote.Admitido)] // borde: FinReal + 15 min
    [InlineData(EstadoSesion.Finalizada, (15 * 60) + 1, AdmisionLote.RechazoGeneral)] // 1 s después
    [InlineData(EstadoSesion.Procesada, 0, AdmisionLote.RechazoGeneral)]
    public void EvaluarLote_EstadosYMargenDeTardios(EstadoSesion estado, int segundosTrasFin, AdmisionLote esperado)
    {
        var sesion = new SesionVentana(estado, estado is EstadoSesion.Programada or EstadoSesion.Cancelada ? null : I, estado is EstadoSesion.Finalizada or EstadoSesion.Procesada ? F : null);
        var r = ClasificadorVentana.EvaluarLote(sesion, F.AddSeconds(segundosTrasFin), Opciones);
        Assert.Equal(esperado, r.Admision);
        if (esperado == AdmisionLote.RechazoGeneral)
        {
            Assert.Equal(estado == EstadoSesion.Procesada ? AnomaliaEvento.AsistenciaProcesada : AnomaliaEvento.EventoTardio, r.MotivoRechazoGeneral);
        }
    }

    [Fact]
    public void EvaluarLote_MargenAUnTick()
    {
        var s = new SesionVentana(EstadoSesion.Finalizada, I, F);
        Assert.Equal(AdmisionLote.Admitido, ClasificadorVentana.EvaluarLote(s, F.AddMinutes(15), Opciones).Admision);
        Assert.Equal(AdmisionLote.RechazoGeneral, ClasificadorVentana.EvaluarLote(s, F.AddMinutes(15).AddTicks(1), Opciones).Admision);
        Assert.Equal(AdmisionLote.Admitido, ClasificadorVentana.EvaluarLote(s, F.AddMinutes(30), new OpcionesVentanaEventos(60, 30)).Admision);
    }

    /// <summary>Ventana de cada evento (sesión Finalizada; ahora = FinReal + 5 min).</summary>
    [Theory]
    [InlineData(TipoEventoParticipante.Ingreso, -60.0, null)] // borde exacto de la anticipación: aceptado (luego AJUSTADO_AL_INICIO)
    [InlineData(TipoEventoParticipante.Ingreso, -60.0001, AnomaliaEvento.FueraDeHorario)]
    [InlineData(TipoEventoParticipante.Salida, -61, AnomaliaEvento.FueraDeHorario)]
    [InlineData(TipoEventoParticipante.Ingreso, 0, null)]
    [InlineData(TipoEventoParticipante.Ingreso, 90, null)] // == FinReal: aceptado
    [InlineData(TipoEventoParticipante.Ingreso, 90.0001, AnomaliaEvento.FueraDeHorario)] // ingreso después del fin
    [InlineData(TipoEventoParticipante.Salida, 92, null)] // salida después del fin: aceptada (AJUSTADO_AL_FIN)
    [InlineData(TipoEventoParticipante.Salida, 95, null)] // == ahora: no es futuro
    [InlineData(TipoEventoParticipante.Salida, 95.0001, AnomaliaEvento.EventoFuturo)]
    [InlineData(TipoEventoParticipante.Ingreso, 200, AnomaliaEvento.EventoFuturo)] // futuro antes que fuera de horario
    public void Clasificar_VentanaDeCadaEvento(TipoEventoParticipante tipo, double minutos, AnomaliaEvento? motivo)
    {
        var s = new SesionVentana(EstadoSesion.Finalizada, I, F);
        var ahora = F.AddMinutes(5);
        var lote = ClasificadorVentana.EvaluarLote(s, ahora, Opciones);
        var c = ClasificadorVentana.Clasificar(lote, s, tipo, M(minutos), ahora, Opciones);
        Assert.Equal(motivo, c.MotivoRechazo);
        Assert.Equal(motivo is null ? ResultadoEvento.Aceptado : ResultadoEvento.Rechazado, c.Resultado);
    }

    [Fact]
    public void Clasificar_EnCurso_IngresoTardioNoEsFueraDeHorario_YRechazoGeneralParaTodos()
    {
        var enCurso = new SesionVentana(EstadoSesion.EnCurso, I, null);
        var ahora = M(200);
        var lote = ClasificadorVentana.EvaluarLote(enCurso, ahora, Opciones);
        Assert.Null(ClasificadorVentana.Clasificar(lote, enCurso, TipoEventoParticipante.Ingreso, M(150), ahora, Opciones).MotivoRechazo);

        var fin = new SesionVentana(EstadoSesion.Finalizada, I, F);
        var tarde = ClasificadorVentana.EvaluarLote(fin, F.AddMinutes(16), Opciones);
        Assert.Equal(AnomaliaEvento.EventoTardio, ClasificadorVentana.Clasificar(tarde, fin, TipoEventoParticipante.Salida, M(10), F.AddMinutes(16), Opciones).MotivoRechazo);
        Assert.Throws<InvalidOperationException>(() => ClasificadorVentana.Clasificar(
            ClasificadorVentana.EvaluarLote(new SesionVentana(EstadoSesion.Programada, null, null), I, Opciones), fin, TipoEventoParticipante.Ingreso, I, I, Opciones));
    }

    // =====================================================================================================
    // Constructor de intervalos
    // =====================================================================================================

    private static int _n;

    private static EventoParaIntervalo E(TipoEventoParticipante tipo, double minutos) => new($"k{Interlocked.Increment(ref _n)}", tipo, M(minutos));

    private static EventoParaIntervalo In(double m) => E(TipoEventoParticipante.Ingreso, m);

    private static EventoParaIntervalo Out(double m) => E(TipoEventoParticipante.Salida, m);

    private static string Texto(IReadOnlyList<IntervaloConexion> l)
        => string.Join(" ", l.Select(i => $"[{(i.EntradaUtc - I).TotalMinutes:0.##}-{(i.SalidaUtc is { } s ? (s - I).TotalMinutes.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "null")}]"));

    private static (string Intervalos, string Anomalias) Construir(EstadoSesion estado, params ParticipanteParaIntervalos[] ps)
    {
        var r = ConstructorIntervalos.Construir(ps, new SesionIntervalos(estado, I, estado == EstadoSesion.EnCurso ? null : F));
        var intervalos = string.Join(" | ", r.IntervalosPorEstudiante.OrderBy(p => p.Key).Select(p => $"{p.Key}:{Texto(p.Value)}"));
        var anomalias = string.Join(",", ps.SelectMany(p => p.EventosAceptados).Where(e => r.AnomaliasPorEvento[e.ClaveIdempotencia] is not null)
            .Select(e => (e.OcurridoEnUtc, Texto: $"{CodigosAnomaliaEvento.ACodigo(r.AnomaliasPorEvento[e.ClaveIdempotencia]!.Value)}@{(e.OcurridoEnUtc - I).TotalMinutes:0.##}")).OrderBy(x => x.OcurridoEnUtc).ThenBy(x => x.Texto, StringComparer.Ordinal).Select(x => x.Texto));
        return (intervalos, anomalias);
    }

    private static ParticipanteParaIntervalos P(string id, int? estudiante, params EventoParaIntervalo[] eventos) => new(id, estudiante, eventos);

    [Fact]
    public void Intervalos_Reconexiones_IngresoRepetido_YSalidaSinEntrada()
    {
        var (i, a) = Construir(
            EstadoSesion.Finalizada,
            P("p1", 1, In(0), Out(20), In(22), Out(50), In(51), Out(90)),
            P("p2", 2, In(1), In(5), Out(30), In(40), Out(90)),
            P("p3", 3, Out(60)),
            P("p4", 4, In(0), Out(30), Out(50)));
        Assert.Equal("1:[0-20] [22-50] [51-90] | 2:[1-30] [40-90] | 3: | 4:[0-30]", i); // 3: sin intervalos (no se inventan)
        Assert.Equal("INGRESO_REPETIDO@5,SALIDA_SIN_ENTRADA@50,SALIDA_SIN_ENTRADA@60", a);
    }

    [Fact]
    public void Intervalos_VariosDispositivosSeUnen_SolapadosOQueSeTocan()
    {
        var (i, _) = Construir(
            EstadoSesion.Finalizada,
            P("a", 7, In(0), Out(90)),
            P("a-movil", 7, In(45), Out(60)), // contenido
            P("b", 8, In(0), Out(10)),
            P("b-movil", 8, In(10), Out(30)), // se tocan en 10
            P("c", 9, In(0), Out(10)),
            P("c-movil", 9, In(11), Out(30))); // separados
        Assert.Equal("7:[0-90] | 8:[0-30] | 9:[0-10] [11-30]", i);
    }

    [Fact]
    public void Intervalos_MismoInstante_SalidaAntesQueIngreso_SeUnen()
    {
        var (i, a) = Construir(EstadoSesion.Finalizada, P("p", 1, In(0), In(10), Out(10), Out(90)));
        Assert.Equal("1:[0-90]", i);
        Assert.Equal(string.Empty, a);
    }

    [Fact]
    public void Intervalos_Desordenados_DanLoMismoQueOrdenados()
    {
        var ordenados = new[] { In(0), Out(40), In(45), Out(90) };
        var (i1, a1) = Construir(EstadoSesion.Finalizada, P("p", 1, ordenados));
        var (i2, a2) = Construir(EstadoSesion.Finalizada, P("p", 1, [.. ordenados.Reverse()]));
        var (i3, _) = Construir(EstadoSesion.Finalizada, P("p", 1, ordenados[2], ordenados[0], ordenados[3], ordenados[1]));
        Assert.Equal("1:[0-40] [45-90]", i1);
        Assert.Equal(i1, i2);
        Assert.Equal(i1, i3);
        Assert.Equal(a1, a2);
    }

    [Fact]
    public void Intervalos_Abiertos_EnCursoNull_FinalizadaCierraEnFinReal_YAjustes()
    {
        Assert.Equal("1:[0-null]", Construir(EstadoSesion.EnCurso, P("p", 1, In(0))).Intervalos);
        Assert.Equal("1:[30-90]", Construir(EstadoSesion.Finalizada, P("p", 1, In(30))).Intervalos);

        var (i, a) = Construir(EstadoSesion.Finalizada, P("p", 1, In(-3), Out(92)));
        Assert.Equal("1:[0-90]", i);
        Assert.Equal("AJUSTADO_AL_INICIO@-3,AJUSTADO_AL_FIN@92", a);

        // Entrada ≥ FinReal (aceptada mientras estaba EnCurso): intervalo de duración cero → se elimina.
        Assert.Equal(string.Empty, Construir(EstadoSesion.Finalizada, P("p", 1, In(90))).Intervalos.Replace("1:", string.Empty, StringComparison.Ordinal));
        Assert.Equal(string.Empty, Construir(EstadoSesion.Finalizada, P("p", 1, In(95))).Intervalos.Replace("1:", string.Empty, StringComparison.Ordinal));

        // Entrada y salida antes del inicio: ambos ajustados al inicio, duración cero → sin intervalo.
        Assert.Equal(string.Empty, Construir(EstadoSesion.Finalizada, P("p", 1, In(-30), Out(-10))).Intervalos.Replace("1:", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Intervalos_NoIdentificado_NoProduceParticipacion_PeroSiAnomalias()
    {
        var r = ConstructorIntervalos.Construir([P("x", null, Out(5), In(10))], new SesionIntervalos(EstadoSesion.Finalizada, I, F));
        Assert.Empty(r.IntervalosPorEstudiante);
        Assert.Equal(2, r.AnomaliasPorEvento.Count);
        Assert.Equal(0, r.Reconexiones(1));
    }

    [Fact]
    public void Intervalos_Deterministas_ConEntradaBarajada()
    {
        var rng = new Random(42);
        var eventos = new List<EventoParaIntervalo>();
        for (var k = 0; k < 40; k++)
        {
            eventos.Add(E(rng.Next(2) == 0 ? TipoEventoParticipante.Ingreso : TipoEventoParticipante.Salida, rng.Next(-10, 100)));
        }

        var esperado = Construir(EstadoSesion.Finalizada, P("p", 1, [.. eventos]));
        for (var vuelta = 0; vuelta < 10; vuelta++)
        {
            var barajados = eventos.OrderBy(_ => rng.Next()).ToArray();
            Assert.Equal(esperado, Construir(EstadoSesion.Finalizada, P("p", 1, barajados)));
        }
    }

    [Fact]
    public void Intervalos_EntradasInvalidas_Lanzan()
    {
        Assert.Throws<ArgumentException>(() => ConstructorIntervalos.Construir([P("a", 1, In(0)), P("a", 1, In(1))], new SesionIntervalos(EstadoSesion.Finalizada, I, F)));
        Assert.Throws<ArgumentException>(() => ConstructorIntervalos.Construir([], new SesionIntervalos(EstadoSesion.Programada, I, null)));
        Assert.Throws<ArgumentException>(() => ConstructorIntervalos.Construir([], new SesionIntervalos(EstadoSesion.Finalizada, I, null)));
        Assert.Throws<ArgumentException>(() => ConstructorIntervalos.Construir([], new SesionIntervalos(EstadoSesion.Finalizada, I, I.AddMinutes(-1))));
    }

    // =====================================================================================================
    // Conciliador
    // =====================================================================================================

    [Fact]
    public void Conciliar_IdenticasNoSeTocan_CambiadasSeActualizan_SobrantesYFaltantes()
    {
        var existentes = new[]
        {
            new ParticipacionExistente(10, 1, M(0), M(90)), // idéntica
            new ParticipacionExistente(11, 1, M(95), M(96)), // sobrante
            new ParticipacionExistente(12, 2, M(0), null), // abierta → se cierra
            new ParticipacionExistente(13, 3, M(0), M(30)), // estudiante no afectado: no se toca
            new ParticipacionExistente(14, 2, M(0), M(5)), // duplicada (misma entrada): se elimina la de mayor Id
        };
        var deseadas = new Dictionary<int, IReadOnlyList<IntervaloConexion>>
        {
            [1] = [new IntervaloConexion(M(0), M(90))],
            [2] = [new IntervaloConexion(M(0), M(90)), new IntervaloConexion(M(91), null)],
        };

        var plan = ConciliadorParticipaciones.Conciliar(existentes, deseadas);

        Assert.Equal([10L], plan.SinCambios);
        Assert.Equal([11L, 14L], plan.Eliminar);
        var act = Assert.Single(plan.Actualizar);
        Assert.Equal((12L, (DateTime?)null, (DateTime?)M(90)), (act.Id, act.SalidaAnteriorUtc, act.SalidaNuevaUtc));
        Assert.Equal(new ParticipacionNueva(2, M(91), null), Assert.Single(plan.Insertar));
        Assert.False(plan.SinEscrituras);

        // Repetir con el estado ya conciliado: sin escrituras.
        var conciliadas = new[] { new ParticipacionExistente(10, 1, M(0), M(90)), new ParticipacionExistente(12, 2, M(0), M(90)), new ParticipacionExistente(20, 2, M(91), null) };
        var otra = ConciliadorParticipaciones.Conciliar(conciliadas, deseadas);
        Assert.True(otra.SinEscrituras);
        Assert.Equal([10L, 12L, 20L], otra.SinCambios.Order());
    }

    [Fact]
    public void Conciliar_AfectadoSinIntervalos_EliminaSusFilas()
    {
        var plan = ConciliadorParticipaciones.Conciliar([new ParticipacionExistente(1, 5, M(0), M(10))], new Dictionary<int, IReadOnlyList<IntervaloConexion>>(), [5]);
        Assert.Equal([1L], plan.Eliminar);
    }
}
