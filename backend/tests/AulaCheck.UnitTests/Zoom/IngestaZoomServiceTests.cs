using System.Reflection;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using AulaCheck.Integrations.Zoom;
using AulaCheck.Pruebas.Compartido;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Zoom;

/// <summary>Reloj fijo para el servicio.</summary>
internal sealed class RelojFijo(DateTime utc) : TimeProvider
{
    public DateTime Ahora { get; set; } = utc;

    public override DateTimeOffset GetUtcNow() => new(Ahora);
}

/// <summary>Proxy que registra las auditorías y falla ante cualquier otra llamada.</summary>
public class AuditoriaProxy : DispatchProxy
{
    public List<AuditoriaSesion> Auditorias { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == nameof(ISesionesClaseRepository.AgregarAuditoria))
        {
            Auditorias.Add((AuditoriaSesion)args![0]!);
            return null;
        }

        throw new InvalidOperationException("QA: llamada no esperada a " + targetMethod?.Name);
    }
}

/// <summary>Repositorio de la ingesta en memoria (una sesión y su reunión); asigna Id a las participaciones.</summary>
internal sealed class IngestaEnMemoria : IIngestaZoomRepository, IUnidadDeTrabajo, IEjecucionSerializada
{
    private long _siguienteId = 100;
    private readonly List<Participacion> _pendientesAlta = [];
    private readonly List<Participacion> _pendientesBaja = [];

    public SesionParaZoom Sesion { get; set; } = null!;

    public ReunionResumen? Reunion { get; set; }

    public List<EstudianteMatriculado> Matriculados { get; } = [];

    public List<EventoParticipante> Eventos { get; } = [];

    public Dictionary<string, int> Vinculos { get; } = new(StringComparer.Ordinal);

    public List<Participacion> Participaciones { get; } = [];

    public Task<SesionParaZoom?> ObtenerSesionAsync(int sesionId, CancellationToken cancellationToken = default) => Task.FromResult<SesionParaZoom?>(sesionId == Sesion.Id ? Sesion : null);

    public Task<ReunionResumen?> ObtenerReunionDeSesionAsync(int sesionId, CancellationToken cancellationToken = default) => Task.FromResult(sesionId == Sesion.Id ? Reunion : null);

    public Task<ReunionResumen?> ObtenerReunionPorIdExternoAsync(string proveedor, string idReunionExterna, CancellationToken cancellationToken = default)
        => Task.FromResult(Reunion is { } r && r.Proveedor == proveedor && r.IdReunionExterna == idReunionExterna ? r : null);

    public void AgregarReunion(ReunionVirtual reunion) => throw new NotSupportedException();

    public Task<IReadOnlyList<EstudianteMatriculado>> ListarMatriculadosActivosAsync(int asignaturaId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<EstudianteMatriculado>>(Matriculados.OrderBy(m => m.NumeroCuenta, StringComparer.Ordinal).ToList());

    public Task<List<EventoParticipante>> ListarEventosParaActualizarAsync(int reunionId, CancellationToken cancellationToken = default) => Task.FromResult(Eventos.ToList());

    public void AgregarEvento(EventoParticipante evento) => Eventos.Add(evento);

    public Task<IReadOnlyDictionary<string, int>> ObtenerVinculosAsync(int reunionId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>(Vinculos, StringComparer.Ordinal));

    public void AgregarVinculo(VinculoParticipante vinculo) => Vinculos[vinculo.IdParticipanteExterno] = vinculo.EstudianteId;

    public Task<List<Participacion>> ListarParticipacionesParaActualizarAsync(int sesionId, CancellationToken cancellationToken = default) => Task.FromResult(Participaciones.ToList());

    public void AgregarParticipacion(Participacion participacion) => _pendientesAlta.Add(participacion);

    public void EliminarParticipacion(Participacion participacion) => _pendientesBaja.Add(participacion);

    public Task<IReadOnlyList<ParticipacionLectura>> ListarParticipacionesAsync(int sesionId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ParticipacionLectura>>(Participaciones
            .Select(p => new ParticipacionLectura(p.Id, p.EstudianteId, Matriculados.First(m => m.Id == p.EstudianteId).NumeroCuenta, "x", p.EntradaUtc, p.SalidaUtc))
            .ToList());

    public Task<IReadOnlyList<EventoLectura>> ListarEventosAsync(int reunionId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<EventoLectura>>(Eventos
            .Select(e => new EventoLectura(e.Id, e.IdParticipanteExterno, e.NombreMostrado, e.Email, e.TipoEvento, e.OcurridoEnUtc, e.RecibidoEnUtc, e.EstudianteId, e.Resultado, e.Anomalia))
            .ToList());

    public IdentidadUsuario? Identidad { get; set; }

    public List<SesionEnCursoEstudiante> EnCurso { get; } = [];

    public Task<IdentidadUsuario?> ObtenerIdentidadUsuarioAsync(int usuarioId, CancellationToken cancellationToken = default) => Task.FromResult(Identidad);

    public Task<IReadOnlyList<SesionEnCursoEstudiante>> ListarSesionesEnCursoDeEstudianteAsync(int estudianteId, string proveedor, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<SesionEnCursoEstudiante>>(EnCurso.ToList());

    public Task<ResultadoGuardado> GuardarCambiosAsync(CancellationToken cancellationToken = default)
    {
        foreach (var p in _pendientesAlta)
        {
            typeof(Participacion).GetProperty(nameof(Participacion.Id))!.SetValue(p, _siguienteId++);
            Participaciones.Add(p);
        }

        Participaciones.RemoveAll(_pendientesBaja.Contains);
        _pendientesAlta.Clear();
        _pendientesBaja.Clear();
        return Task.FromResult(ResultadoGuardado.Guardado);
    }

    public async Task<EjecucionExclusiva<T>> EjecutarAsync<T>(string recurso, TimeSpan espera, Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo, CancellationToken cancellationToken = default)
    {
        var r = await trabajo(cancellationToken);
        return new EjecucionExclusiva<T>(true, r.Valor);
    }
}

/// <summary>
/// Fase 7: <see cref="IngestaZoomService"/> con la persistencia en memoria y el simulador REAL. Cubre reglas difíciles
/// de reproducir contra la base (un correo compartido por dos matriculados es imposible por
/// <c>UX_Estudiantes_EmailInstitucional</c>) y contrasta los 9 escenarios con el README sin tocar AulaCheckDB.
/// </summary>
public sealed class IngestaZoomServiceTests
{
    private static readonly DateTime Inicio = new(2031, 4, 7, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Solicitante Admin = new(1, RolUsuario.Administrador);

    private static (IngestaZoomService Servicio, IngestaEnMemoria Datos, AuditoriaProxy Auditoria, RelojFijo Reloj) Crear(int matriculados = 5, EstadoSesion estado = EstadoSesion.Finalizada)
    {
        var datos = new IngestaEnMemoria
        {
            Sesion = new SesionParaZoom(7, 3, 2, estado, Inicio, estado == EstadoSesion.Finalizada ? Inicio.AddMinutes(90) : null),
            Reunion = new ReunionResumen(11, 7, "ZoomSimulator", "SIM-ZOOM-S7-QA", Inicio.AddDays(-1), 0),
        };
        for (var i = 1; i <= matriculados; i++)
        {
            datos.Matriculados.Add(new EstudianteMatriculado(500 + i, $"QA-{i:00}", $"[QA] E{i}", $"qa-{i}@qa.aulacheck.test"));
        }

        var auditoria = DispatchProxy.Create<ISesionesClaseRepository, AuditoriaProxy>();
        var reloj = new RelojFijo(Inicio.AddMinutes(95));
        var servicio = new IngestaZoomService(
            datos,
            auditoria,
            DispatchProxy.Create<IPerfilesAcademicos, AuditoriaProxy>(),
            datos,
            datos,
            new SimulatedZoomProvider(new ZoomSimulatorOptions(), CarpetaTemporalQa.RaizRepositorio()),
            Options.Create(new SesionesOptions()),
            Options.Create(new ZoomOptions()),
            reloj,
            NullLogger<IngestaZoomService>.Instance);
        return (servicio, datos, (AuditoriaProxy)(object)auditoria, reloj);
    }

    private static string Intervalos(IngestaEnMemoria d)
        => string.Join(" | ", Enumerable.Range(1, d.Matriculados.Count).Select(i =>
        {
            var ps = d.Participaciones.Where(p => p.EstudianteId == 500 + i).OrderBy(p => p.EntradaUtc).ToList();
            return ps.Count == 0 ? "—" : string.Join(" ", ps.Select(p => $"[{(p.EntradaUtc - Inicio).TotalMinutes:0}-{(p.SalidaUtc is { } s ? (s - Inicio).TotalMinutes.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "null")}]"));
        }));

    /// <summary>Oráculo: tabla "Escenarios y resultado esperado" del README de simulators/data/zoom.</summary>
    [Theory]
    [InlineData("asistencia-normal", "10|10|0|10|0|0", "AJUSTADO_AL_INICIO:SIM-P-0001:-3", "[0-90] | [0-89] | [0-90] | [1-90] | [2-88]")]
    [InlineData("llegada-tarde", "10|10|0|10|0|0", "", "[0-90] | [1-90] | [20-90] | [35-90] | [60-90]")]
    [InlineData("reconexiones", "19|19|0|19|0|0", "INGRESO_REPETIDO:SIM-P-0002:5", "[0-20] [22-50] [51-90] | [1-30] [40-90] | [0-90] | [0-90] | —")]
    [InlineData("salida-temprana", "8|8|0|8|0|0", "", "[0-90] | [0-30] | [0-60] | [2-45] | —")]
    [InlineData("no-identificados", "10|10|0|10|0|3", "", "[0-90] | [0-90] | — | — | —")]
    [InlineData("eventos-duplicados", "11|6|5|6|0|0", "", "[0-90] | [0-90] | [5-85] | — | —")]
    [InlineData("eventos-desordenados", "8|8|0|8|0|0", "", "[0-40] [45-90] | [0-90] | [10-70] | — | —")]
    [InlineData("salida-sin-entrada", "6|6|0|6|0|0", "SALIDA_SIN_ENTRADA:SIM-P-0003:50,SALIDA_SIN_ENTRADA:SIM-P-0001:60", "— | [0-90] | [0-30] | — | —")]
    [InlineData("conectado-al-finalizar", "5|5|0|5|0|1", "AJUSTADO_AL_FIN:SIM-P-0002:92", "[0-90] | [0-90] | [30-90] | — | —")]
    public async Task Escenarios_ComoElReadme_EnMemoria(string nombre, string contadores, string anomalias, string intervalos)
    {
        var (s, d, _, _) = Crear();
        var r = await s.EjecutarEscenarioAsync(7, nombre, ModoTiempo.Real, Admin);

        Assert.True(r.EsCorrecto, r.Detalle);
        var v = r.Valor!;
        Assert.Equal(contadores, $"{v.Recibidos}|{v.Nuevos}|{v.Duplicados}|{v.Aceptados}|{v.Rechazados}|{v.NoIdentificados}");
        Assert.Equal(anomalias, string.Join(",", v.Anomalias.Select(a => $"{a.Codigo}:{a.IdParticipante}:{(a.OcurridoEnUtc - Inicio).TotalMinutes:0}")));
        Assert.Equal(intervalos, Intervalos(d));

        // Repetir el escenario: todo duplicado y nada cambia (mismos Id).
        var ids = d.Participaciones.Select(p => p.Id).Order().ToList();
        var r2 = (await s.EjecutarEscenarioAsync(7, nombre, ModoTiempo.Real, Admin)).Valor!;
        Assert.Equal((0, v.Recibidos, 0, 0, 0), (r2.Nuevos, r2.Duplicados, r2.Participaciones.Creadas, r2.Participaciones.Actualizadas, r2.Participaciones.Eliminadas));
        Assert.Equal(ids, d.Participaciones.Select(p => p.Id).Order());
        var rep = (await s.ReprocesarAsync(7, Admin)).Valor!;
        Assert.Equal((0, 0, 0), (rep.Participaciones.Creadas, rep.Participaciones.Actualizadas, rep.Participaciones.Eliminadas));
        Assert.Equal(ids, d.Participaciones.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task CorreoCompartidoPorDosMatriculados_NoIdentificaANadie()
    {
        var (s, d, _, _) = Crear(matriculados: 3);
        d.Matriculados[2] = d.Matriculados[2] with { EmailInstitucional = "  QA-2@qa.aulacheck.test " }; // mismo correo que el 2.º (mayúsculas y espacios)
        var lote = new LoteEventosReunion("ZoomSimulator", "SIM-ZOOM-S7-QA",
        [
            new EventoReunionExterno(TipoEventoReunion.ParticipantJoined, "P-1", "Uno", "qa-1@qa.aulacheck.test", Inicio.AddMinutes(1)),
            new EventoReunionExterno(TipoEventoReunion.ParticipantJoined, "P-2", "Dos", "qa-2@qa.aulacheck.test", Inicio.AddMinutes(1)),
        ]);

        var r = (await s.IngerirAsync(lote)).Valor!;

        Assert.Equal(1, r.NoIdentificados);
        Assert.Equal([501], d.Participaciones.Select(p => p.EstudianteId));
        Assert.Null(d.Eventos.Single(e => e.IdParticipanteExterno == "P-2").EstudianteId);
    }

    [Fact]
    public async Task PrimerCorreoNoNulo_DeTodosLosEventos_YComparacionSinMayusculasNiEspacios()
    {
        var (s, d, _, _) = Crear(matriculados: 2);
        var lote = new LoteEventosReunion("ZoomSimulator", "SIM-ZOOM-S7-QA",
        [
            new EventoReunionExterno(TipoEventoReunion.ParticipantJoined, "P-1", "Uno", null, Inicio.AddMinutes(1)),
            new EventoReunionExterno(TipoEventoReunion.ParticipantLeft, "P-1", "Uno", " QA-1@QA.AulaCheck.test ", Inicio.AddMinutes(30)),
        ]);

        var r = (await s.IngerirAsync(lote)).Valor!;

        Assert.Equal(0, r.NoIdentificados);
        Assert.All(d.Eventos, e => Assert.Equal(501, e.EstudianteId));
        Assert.Equal("[1-30] | —", Intervalos(d));
    }

    [Fact]
    public async Task VinculoConEstudianteQuePierdeLaMatricula_DejaDeIdentificar_YElReprocesoEliminaSusParticipaciones()
    {
        var (s, d, auditoria, _) = Crear(matriculados: 2);
        await s.IngerirAsync(new LoteEventosReunion("ZoomSimulator", "SIM-ZOOM-S7-QA",
            [new EventoReunionExterno(TipoEventoReunion.ParticipantJoined, "P-X", "Sin correo", null, Inicio.AddMinutes(3))]));
        var v = await s.VincularAsync(7, "P-X", 502, Admin);
        Assert.True(v.EsCorrecto, v.Detalle);
        Assert.Equal("— | [3-90]", Intervalos(d));
        var a = Assert.Single(auditoria.Auditorias);
        Assert.Equal(AccionAuditoriaSesion.ParticipanteVinculado, a.Accion);
        Assert.DoesNotContain("@", a.Detalle!, StringComparison.Ordinal);
        Assert.DoesNotContain("Sin correo", a.Detalle!, StringComparison.Ordinal);

        d.Matriculados.RemoveAll(m => m.Id == 502);
        var r = (await s.ReprocesarAsync(7, Admin)).Valor!;
        Assert.Equal(1, r.Participaciones.Eliminadas);
        Assert.Empty(d.Participaciones);
        Assert.Null(Assert.Single(d.Eventos).EstudianteId);
        Assert.Equal(0, r.NoIdentificados); // con vínculo no cuenta como "no identificado" (aunque ya no identifique)
    }

    [Fact]
    public async Task EnCurso_IntervalosAbiertos_YEventoFuturoConElRelojDelServidor()
    {
        var (s, d, _, reloj) = Crear(estado: EstadoSesion.EnCurso);
        reloj.Ahora = Inicio.AddMinutes(40);
        var r = (await s.EjecutarEscenarioAsync(7, "conectado-al-finalizar", ModoTiempo.Real, Admin)).Valor!;

        // La salida en 92 todavía es futura con la sesión en curso a los 40 minutos.
        Assert.Equal("EVENTO_FUTURO:SIM-P-0002:92", string.Join(",", r.Anomalias.Select(a => $"{a.Codigo}:{a.IdParticipante}:{(a.OcurridoEnUtc - Inicio).TotalMinutes:0}")));
        Assert.Equal((4, 1), (r.Aceptados, r.Rechazados));
        Assert.Equal("[0-null] | [0-null] | [30-null] | — | —", Intervalos(d));
    }
}
