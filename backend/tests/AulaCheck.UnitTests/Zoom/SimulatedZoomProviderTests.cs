using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Integrations.Zoom;
using AulaCheck.Pruebas.Compartido;

namespace AulaCheck.UnitTests.Zoom;

/// <summary>
/// Fase 7: <see cref="SimulatedZoomProvider"/> sobre los 9 escenarios reales de <c>simulators/data/zoom</c> (solo
/// lectura) y el generador aleatorio: marcadores, tiempos <c>Real</c>/<c>Escalado</c>, participantes omitidos,
/// reproducibilidad por semilla, límites y errores con código.
/// </summary>
public sealed class SimulatedZoomProviderTests
{
    private static readonly DateTime Inicio = new(2031, 4, 7, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Fin = Inicio.AddMinutes(90);

    private static readonly string[] Escenarios =
    [
        "asistencia-normal", "conectado-al-finalizar", "eventos-desordenados", "eventos-duplicados", "llegada-tarde",
        "no-identificados", "reconexiones", "salida-sin-entrada", "salida-temprana",
    ];

    private static SimulatedZoomProvider Proveedor(string? ruta = null)
        => new(new ZoomSimulatorOptions { RutaDatos = ruta ?? ZoomSimulatorOptions.RutaDatosPorDefecto }, CarpetaTemporalQa.RaizRepositorio());

    private static List<ParticipanteConocido> Matriculados(int n)
        => Enumerable.Range(1, n).Select(i => new ParticipanteConocido($"[QA] Estudiante {i}", $"qa-{i}@qa.aulacheck.test")).ToList();

    private static ContextoReunion Contexto(ModoTiempo modo = ModoTiempo.Real, int matriculados = 5, DateTime? fin = null)
        => new("SIM-ZOOM-QA-1", Inicio, fin ?? Fin, modo, Matriculados(matriculados));

    [Fact]
    public void ListarEscenarios_LosNueveConSusDatos()
    {
        var lista = Proveedor().ListarEscenarios();
        Assert.Equal(Escenarios, lista.Select(e => e.Nombre));
        Assert.All(lista, e =>
        {
            Assert.Equal(90, e.DuracionNominalMinutos);
            Assert.InRange(e.Eventos, 1, 500);
            Assert.StartsWith("Datos simulados.", e.Descripcion, StringComparison.Ordinal);
        });
        Assert.Equal("ZoomSimulator", Proveedor().Proveedor);
    }

    [Theory]
    [InlineData("asistencia-normal", 10)]
    [InlineData("llegada-tarde", 10)]
    [InlineData("reconexiones", 19)]
    [InlineData("salida-temprana", 8)]
    [InlineData("no-identificados", 10)]
    [InlineData("eventos-duplicados", 11)]
    [InlineData("eventos-desordenados", 8)]
    [InlineData("salida-sin-entrada", 6)]
    [InlineData("conectado-al-finalizar", 5)]
    public void Escenario_Real_ConCincoMatriculados_EventosYMarcadores(string nombre, int eventos)
    {
        var lote = Proveedor().ObtenerEscenario(nombre, Contexto());

        Assert.Equal(("ZoomSimulator", "SIM-ZOOM-QA-1", 0), (lote.Proveedor, lote.IdReunionExterna, lote.ParticipantesOmitidos));
        Assert.Equal(eventos, lote.Eventos.Count);
        Assert.All(lote.Eventos, e =>
        {
            Assert.DoesNotContain("{", e.NombreMostrado, StringComparison.Ordinal); // marcadores sustituidos
            Assert.True(e.Email is null || e.Email.EndsWith("@qa.aulacheck.test", StringComparison.Ordinal) || e.Email.EndsWith("@invitado.zoom.test", StringComparison.Ordinal), e.Email);
            Assert.Equal(DateTimeKind.Utc, e.OcurridoEnUtc.Kind);
            Assert.Equal(0, e.OcurridoEnUtc.Ticks % TimeSpan.TicksPerSecond); // redondeado al segundo
            Assert.Matches("^[A-Za-z0-9._-]{1,64}$", e.IdParticipante); // D7-1: sin dos puntos
        });

        // SIM-P-000N es el matriculado N (nombre y correo del mismo marcador).
        foreach (var e in lote.Eventos.Where(e => e.IdParticipante.StartsWith("SIM-P-000", StringComparison.Ordinal)))
        {
            var n = int.Parse(e.IdParticipante[^1..], System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(($"[QA] Estudiante {n}", $"qa-{n}@qa.aulacheck.test"), (e.NombreMostrado, e.Email));
        }
    }

    [Fact]
    public void Escenario_Real_TiemposSonInicioMasDesfase()
    {
        var lote = Proveedor().ObtenerEscenario("conectado-al-finalizar", Contexto());
        Assert.Equal([0d, 0d, 15d, 30d, 92d], lote.Eventos.Select(e => (e.OcurridoEnUtc - Inicio).TotalMinutes));

        var dup = Proveedor().ObtenerEscenario("eventos-duplicados", Contexto());
        Assert.Equal(2, dup.Eventos.Count(e => e.IdParticipante == "SIM-P-0003" && e.Tipo == TipoEventoReunion.ParticipantJoined && e.OcurridoEnUtc == Inicio.AddMinutes(5))); // 5,005 min → 5 min

        var desordenado = Proveedor().ObtenerEscenario("eventos-desordenados", Contexto());
        Assert.Equal(TipoEventoReunion.ParticipantLeft, desordenado.Eventos[0].Tipo); // el orden del archivo se conserva
    }

    [Theory]
    [InlineData(5, 0, 10)]
    [InlineData(2, 3, 4)] // README: con 2 matriculados, asistencia-normal produce 4 eventos
    [InlineData(0, 5, 0)]
    public void Escenario_ConMenosMatriculados_OmiteParticipantes(int matriculados, int omitidos, int eventos)
    {
        var lote = Proveedor().ObtenerEscenario("asistencia-normal", Contexto(matriculados: matriculados));
        Assert.Equal(omitidos, lote.ParticipantesOmitidos);
        Assert.Equal(eventos, lote.Eventos.Count);
    }

    [Theory]
    [InlineData("asistencia-normal")]
    [InlineData("conectado-al-finalizar")]
    [InlineData("reconexiones")]
    public void Escenario_Escalado_ConservaLaForma_YNuncaSuperaElFinEfectivo(string nombre)
    {
        var finEfectivo = Inicio.AddMinutes(30); // 1/3 de la duración nominal
        var real = Proveedor().ObtenerEscenario(nombre, Contexto());
        var escalado = Proveedor().ObtenerEscenario(nombre, Contexto(ModoTiempo.Escalado, fin: finEfectivo));

        Assert.Equal(real.Eventos.Count, escalado.Eventos.Count);
        for (var i = 0; i < real.Eventos.Count; i++)
        {
            var r = real.Eventos[i];
            var s = escalado.Eventos[i];
            Assert.Equal((r.Tipo, r.IdParticipante), (s.Tipo, s.IdParticipante));
            Assert.True(s.OcurridoEnUtc <= finEfectivo, $"{s.OcurridoEnUtc:O} > fin efectivo");
            var esperado = Inicio.AddSeconds(Math.Round((r.OcurridoEnUtc - Inicio).TotalSeconds / 3, MidpointRounding.AwayFromZero));
            Assert.Equal(esperado > finEfectivo ? finEfectivo : esperado, s.OcurridoEnUtc);
        }

        // Con fin efectivo == inicio, todos los instantes no negativos colapsan en el inicio.
        var nulo = Proveedor().ObtenerEscenario(nombre, Contexto(ModoTiempo.Escalado, fin: Inicio));
        Assert.All(nulo.Eventos, e => Assert.True(e.OcurridoEnUtc <= Inicio));
    }

    [Theory]
    [InlineData("no-existe")]
    [InlineData("../escenarios/asistencia-normal")]
    [InlineData("ASISTENCIA-NORMAL")]
    [InlineData("")]
    public void Escenario_Inexistente_EsEscenarioNoEncontrado(string nombre)
    {
        var ex = Assert.Throws<ProveedorReunionException>(() => Proveedor().ObtenerEscenario(nombre, Contexto()));
        Assert.Equal(ProveedorReunionException.EscenarioNoEncontrado, ex.CodigoEfectivo);
    }

    [Fact]
    public void Contexto_Invalido_EsContextoInvalido_YRutaInexistenteEsLecturaFallida()
    {
        Assert.Equal(ProveedorReunionException.ContextoInvalido, Assert.Throws<ProveedorReunionException>(() => Proveedor().ObtenerEscenario("asistencia-normal", Contexto(ModoTiempo.Escalado, fin: Inicio.AddMinutes(-1)))).CodigoEfectivo);
        Assert.Equal(ProveedorReunionException.ContextoInvalido, Assert.Throws<ProveedorReunionException>(() => Proveedor().ObtenerEscenario("asistencia-normal", Contexto() with { IdReunionExterna = " " })).CodigoEfectivo);
        Assert.Equal(ProveedorReunionException.ContextoInvalido, Assert.Throws<ProveedorReunionException>(() => Proveedor().ObtenerEscenario("asistencia-normal", Contexto() with { Matriculados = [new ParticipanteConocido("x", " ")] })).CodigoEfectivo);
        Assert.Equal(ProveedorReunionException.LecturaFallida, Assert.Throws<ProveedorReunionException>(() => Proveedor(".tools/no-existe-qa-zoom").ListarEscenarios()).CodigoEfectivo);
    }

    /// <summary>D7-1 (corregido): un escenario con un identificador con ':' es un formato inválido del simulador.</summary>
    [Fact]
    public void Escenario_ConDosPuntosEnElIdentificador_EsFormatoInvalido()
    {
        var raiz = CarpetaTemporalQa.Crear();
        try
        {
            Directory.CreateDirectory(Path.Combine(raiz, "escenarios"));
            var origen = Path.Combine(CarpetaTemporalQa.RaizRepositorio(), "simulators", "data", "zoom", "escenarios", "conectado-al-finalizar.json");
            File.WriteAllText(Path.Combine(raiz, "escenarios", "conectado-al-finalizar.json"), File.ReadAllText(origen).Replace("\"SIM-P-0101\"", "\"SIM:P-0101\"", StringComparison.Ordinal));
            var ex = Assert.Throws<ProveedorReunionException>(() => Proveedor(raiz).ObtenerEscenario("conectado-al-finalizar", Contexto()));
            Assert.Equal(ProveedorReunionException.FormatoInvalido, ex.CodigoEfectivo);
        }
        finally
        {
            CarpetaTemporalQa.Borrar(raiz);
        }
    }

    // =====================================================================================================
    // Generador aleatorio
    // =====================================================================================================

    private static string Firma(LoteEventosReunion lote)
        => string.Join(";", lote.Eventos.Select(e => $"{e.Tipo}|{e.IdParticipante}|{e.NombreMostrado}|{e.Email}|{(e.OcurridoEnUtc - Inicio).TotalSeconds}"));

    [Theory]
    [InlineData(1, 1, 0, 0)]
    [InlineData(42, 10, 20, 2)]
    [InlineData(-7, 30, 50, 5)]
    [InlineData(int.MaxValue, 60, 0, 5)]
    public void Aleatorio_MismaSemillaMismoResultado_YRespetaLosLimites(int semilla, int participantes, int porcentaje, int reconexiones)
    {
        var p = new ParametrosGeneracion(semilla, participantes, porcentaje, reconexiones);
        var a = Proveedor().GenerarAleatorio(p, Contexto(matriculados: 60));
        var b = Proveedor().GenerarAleatorio(p, Contexto(matriculados: 60));

        Assert.Equal(Firma(a), Firma(b));
        Assert.InRange(a.Eventos.Count, participantes, 500);
        Assert.All(a.Eventos, e => Assert.InRange(e.OcurridoEnUtc, Inicio, Fin));
        Assert.Equal(participantes, a.Eventos.Select(e => e.IdParticipante).Distinct().Count());
        Assert.Equal(0, a.ParticipantesOmitidos);

        // Por participante: alternan ingreso/salida empezando por ingreso, en orden cronológico y sin repetir segundo.
        foreach (var g in a.Eventos.GroupBy(e => e.IdParticipante))
        {
            var lista = g.ToList();
            for (var i = 0; i < lista.Count; i++)
            {
                Assert.Equal(i % 2 == 0 ? TipoEventoReunion.ParticipantJoined : TipoEventoReunion.ParticipantLeft, lista[i].Tipo);
                Assert.True(i == 0 || lista[i].OcurridoEnUtc > lista[i - 1].OcurridoEnUtc);
            }

            Assert.InRange((lista.Count - 1) / 2, 0, reconexiones);
        }

        var invitados = a.Eventos.Where(e => e.Email is null || e.Email.EndsWith("@invitado.zoom.test", StringComparison.Ordinal)).Select(e => e.IdParticipante).Distinct().Count();
        Assert.Equal((int)Math.Round(participantes * porcentaje / 100d, MidpointRounding.AwayFromZero), invitados);

        Assert.NotEqual(Firma(a), Firma(Proveedor().GenerarAleatorio(p with { Semilla = unchecked(semilla + 1) }, Contexto(matriculados: 60))));
    }

    [Fact]
    public void Aleatorio_MaximoQuinientosEventos()
    {
        var lote = Proveedor().GenerarAleatorio(new ParametrosGeneracion(7, 60, 0, 5), Contexto(matriculados: 60));
        Assert.InRange(lote.Eventos.Count, 60, 500);
    }

    [Theory]
    [InlineData(10, 0, 3, 7)] // 10 pedidos, 3 matriculados → 7 omitidos
    [InlineData(10, 50, 3, 2)] // 5 invitados + 3 de 5 conocidos → 2 omitidos
    [InlineData(4, 0, 0, 4)]
    public void Aleatorio_ParticipantesOmitidos(int participantes, int porcentaje, int matriculados, int omitidos)
    {
        var lote = Proveedor().GenerarAleatorio(new ParametrosGeneracion(3, participantes, porcentaje, 1), Contexto(matriculados: matriculados));
        Assert.Equal(omitidos, lote.ParticipantesOmitidos);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(61, 0, 0)]
    [InlineData(10, -1, 0)]
    [InlineData(10, 51, 0)]
    [InlineData(10, 0, -1)]
    [InlineData(10, 0, 6)]
    public void Aleatorio_ParametrosFueraDeLimites_SonParametrosInvalidos(int participantes, int porcentaje, int reconexiones)
    {
        var ex = Assert.Throws<ProveedorReunionException>(() => Proveedor().GenerarAleatorio(new ParametrosGeneracion(1, participantes, porcentaje, reconexiones), Contexto()));
        Assert.Equal(ProveedorReunionException.ParametrosInvalidos, ex.CodigoEfectivo);
    }

    [Fact]
    public void Aleatorio_FinAnteriorAlInicio_EsContextoInvalido()
    {
        var ex = Assert.Throws<ProveedorReunionException>(() => Proveedor().GenerarAleatorio(new ParametrosGeneracion(1, 5, 0, 0), Contexto(ModoTiempo.Real, fin: Inicio.AddMinutes(-1))));
        Assert.Equal(ProveedorReunionException.ContextoInvalido, ex.CodigoEfectivo);
    }
}
