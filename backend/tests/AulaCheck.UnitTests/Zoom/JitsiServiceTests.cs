using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Pruebas.Compartido;
using AulaCheck.Application.Jitsi;
using AulaCheck.Application.Sesiones;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Enums;
using AulaCheck.Integrations.Zoom;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Zoom;

/// <summary>Control de acceso por rol y reglas de estado para entrar a una reunión real de Jitsi (persistencia en memoria).</summary>
public sealed class JitsiServiceTests
{
    private static readonly DateTime Inicio = new(2031, 4, 7, 14, 0, 0, DateTimeKind.Utc);
    private static readonly Solicitante Docente2 = new(20, RolUsuario.Docente);
    private static readonly Solicitante OtroDocente = new(21, RolUsuario.Docente);
    private static readonly Solicitante Alumno = new(30, RolUsuario.Estudiante);
    private static readonly Solicitante AlumnoAjeno = new(31, RolUsuario.Estudiante);
    private static readonly Solicitante Admin = new(1, RolUsuario.Administrador);

    private sealed class Perfiles : IPerfilesAcademicos
    {
        public Task<PerfilDocente?> ObtenerDocentePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
            => Task.FromResult<PerfilDocente?>(usuarioId switch { 20 => new PerfilDocente(2, "D-02", null), 21 => new PerfilDocente(9, "D-09", null), _ => null });

        public Task<PerfilEstudiante?> ObtenerEstudiantePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
            => Task.FromResult<PerfilEstudiante?>(usuarioId switch { 30 => new PerfilEstudiante(501, "QA-01", "qa-1@qa.aulacheck.test"), 31 => new PerfilEstudiante(999, "QA-99", "qa-99@qa.aulacheck.test"), _ => null });
    }

    private sealed class EmisorFalso(bool habilitado = true) : IEmisorEnlacesReunion
    {
        public string Proveedor => JitsiOptions.Proveedor;

        public bool Habilitado => habilitado;

        public IdentidadReunion? Ultima { get; private set; }

        public bool? UltimaModerador { get; private set; }

        public string CrearEnlace(string sala, IdentidadReunion identidad, bool moderador)
        {
            Ultima = identidad;
            UltimaModerador = moderador;
            return $"https://8x8.vc/app/{sala}?jwt=token-de-prueba";
        }
    }

    private static (JitsiService Servicio, IngestaEnMemoria Datos, EmisorFalso Emisor) Crear(
        EstadoSesion estado = EstadoSesion.EnCurso, string proveedor = JitsiOptions.Proveedor, bool habilitado = true)
    {
        var datos = new IngestaEnMemoria
        {
            Sesion = new SesionParaZoom(7, 3, 2, estado, Inicio, null),
            Reunion = new ReunionResumen(11, 7, proveedor, "aulacheck-s7-abcd1234", Inicio.AddDays(-1), 0),
            Identidad = new IdentidadUsuario("Docente QA", "docente@qa.aulacheck.test"),
        };
        datos.Matriculados.Add(new EstudianteMatriculado(501, "QA-01", "[QA] Ana", "qa-1@qa.aulacheck.test"));
        var zoom = new IngestaZoomService(
            datos, System.Reflection.DispatchProxy.Create<ISesionesClaseRepository, AuditoriaProxy>(), new Perfiles(), datos, datos,
            new SimulatedZoomProvider(new ZoomSimulatorOptions(), CarpetaTemporalQa.RaizRepositorio()),
            Options.Create(new SesionesOptions()), Options.Create(new ZoomOptions()), new RelojFijo(Inicio.AddMinutes(5)),
            NullLogger<IngestaZoomService>.Instance);
        var emisor = new EmisorFalso(habilitado);
        var servicio = new JitsiService(zoom, datos, new Perfiles(), emisor, Options.Create(new JitsiOptions { Habilitado = habilitado, AppId = "app" }), NullLogger<JitsiService>.Instance);
        return (servicio, datos, emisor);
    }

    [Fact]
    public async Task Docente_DeLaAsignatura_EntraComoModerador()
    {
        var (s, _, emisor) = Crear();
        var r = await s.UnirseAsync(7, Docente2);
        Assert.True(r.EsCorrecto);
        Assert.True(r.Valor!.Moderador);
        Assert.True(emisor.UltimaModerador);
        Assert.Equal("docente@qa.aulacheck.test", emisor.Ultima!.Email);
    }

    [Fact]
    public async Task Docente_DeLaAsignatura_PuedeEntrarAntesDeIniciar()
    {
        var (s, _, _) = Crear(EstadoSesion.Programada);
        Assert.True((await s.UnirseAsync(7, Docente2)).EsCorrecto);
    }

    [Fact]
    public async Task Docente_DeOtraAsignatura_RecibeNoEncontrado()
    {
        var (s, _, _) = Crear();
        var r = await s.UnirseAsync(7, OtroDocente);
        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
    }

    [Fact]
    public async Task Estudiante_Matriculado_EntraComoParticipanteConSuCorreo()
    {
        var (s, _, emisor) = Crear();
        var r = await s.UnirseAsync(7, Alumno);
        Assert.True(r.EsCorrecto);
        Assert.False(r.Valor!.Moderador);
        Assert.Equal("qa-1@qa.aulacheck.test", emisor.Ultima!.Email);
        Assert.Equal("est-501", emisor.Ultima.Id);
    }

    [Fact]
    public async Task Estudiante_NoMatriculado_RecibeNoEncontrado()
    {
        var (s, _, _) = Crear();
        Assert.Equal(TipoResultado.NoEncontrado, (await s.UnirseAsync(7, AlumnoAjeno)).Tipo);
    }

    [Theory]
    [InlineData(EstadoSesion.Programada)]
    [InlineData(EstadoSesion.Finalizada)]
    [InlineData(EstadoSesion.Procesada)]
    [InlineData(EstadoSesion.Cancelada)]
    public async Task Estudiante_ConSesionNoEnCurso_RecibeNoProcesable(EstadoSesion estado)
    {
        var (s, _, _) = Crear(estado);
        var r = await s.UnirseAsync(7, Alumno);
        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(CodigosZoom.SesionNoActiva, r.Codigo);
    }

    [Fact]
    public async Task Administrador_NoEntraComoParticipante()
        => Assert.Equal(TipoResultado.NoEncontrado, (await Crear().Servicio.UnirseAsync(7, Admin)).Tipo);

    [Fact]
    public async Task ReunionSimulada_NoOfreceEnlaceDeJitsi()
        => Assert.Equal(TipoResultado.NoEncontrado, (await Crear(proveedor: "ZoomSimulator").Servicio.UnirseAsync(7, Docente2)).Tipo);

    [Fact]
    public async Task SesionInexistente_RecibeNoEncontrado()
        => Assert.Equal(TipoResultado.NoEncontrado, (await Crear().Servicio.UnirseAsync(999, Docente2)).Tipo);

    [Fact]
    public async Task IntegracionApagada_RecibeNoProcesableConCodigo()
    {
        var r = await Crear(habilitado: false).Servicio.UnirseAsync(7, Docente2);
        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(JitsiService.CodigoNoHabilitado, r.Codigo);
    }

    [Fact]
    public async Task Estudiante_VeSusSesionesEnCurso_YUnDocenteNo()
    {
        var (s, datos, _) = Crear();
        datos.EnCurso.Add(new SesionEnCursoEstudiante(7, 3, "QA-1", "Asignatura QA", "Clase", Inicio));
        Assert.Single((await s.ListarEnCursoDeEstudianteAsync(Alumno)).Valor!);
        Assert.Equal(TipoResultado.NoEncontrado, (await s.ListarEnCursoDeEstudianteAsync(Docente2)).Tipo);
    }

    // ---------------------------------------------------------------- Webhook → ingesta → asistencia
    [Fact]
    public async Task Webhook_Ingreso_SeIngiereYSeIdentificaPorCorreo()
    {
        var (s, datos, _) = Crear();
        var cuerpo = "{\"idempotencyKey\":\"k1\",\"eventType\":\"PARTICIPANT_JOINED\",\"fqn\":\"app/aulacheck-s7-abcd1234\","
                     + $"\"timestamp\":{new DateTimeOffset(Inicio.AddMinutes(2)).ToUnixTimeMilliseconds()},"
                     + "\"data\":{\"id\":\"est-501\",\"name\":\"Ana\",\"email\":\"qa-1@qa.aulacheck.test\",\"participantId\":\"p1\"}}";
        // La reunión del fake es de Jitsi: el lote debe aceptarse y quedar identificado con el estudiante 501.
        datos.Reunion = new ReunionResumen(11, 7, JitsiOptions.Proveedor, "aulacheck-s7-abcd1234", Inicio.AddDays(-1), 0);
        Assert.Equal(ResultadoWebhook.Aceptado, await s.ProcesarWebhookAsync(cuerpo));
        var e = Assert.Single(datos.Eventos);
        Assert.Equal(501, e.EstudianteId);
        Assert.Equal(TipoEventoParticipante.Ingreso, e.TipoEvento);
    }

    [Fact]
    public async Task Webhook_SalaDesconocida_SeIgnora()
    {
        var (s, datos, _) = Crear();
        var cuerpo = "{\"idempotencyKey\":\"k1\",\"eventType\":\"PARTICIPANT_JOINED\",\"fqn\":\"app/otra-sala\",\"timestamp\":1763434800000,"
                     + "\"data\":{\"participantId\":\"p1\",\"name\":\"X\"}}";
        Assert.Equal(ResultadoWebhook.Ignorado, await s.ProcesarWebhookAsync(cuerpo));
        Assert.Empty(datos.Eventos);
    }
}
