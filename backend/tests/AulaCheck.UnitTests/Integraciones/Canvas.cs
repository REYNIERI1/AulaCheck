using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;
using AulaCheck.Integrations.Canvas;

namespace AulaCheck.UnitTests.Integraciones;

/// <summary>Constructores de instantáneas y estados locales para las pruebas puras de la Fase 5.</summary>
internal static class Canvas
{
    public const string Proveedor = "CanvasSimulator";
    public const string Periodo = "2026-III";
    public const string DocenteEmail = "doc@x.test";
    public const int DocenteId = 7;

    public static readonly UmbralRetiro UmbralPorDefecto = new(50, 2);

    public static CursoExterno Curso(string id, string codigo = "IS1", string docente = DocenteEmail, string? nombre = null, string seccion = "A", string periodo = Periodo)
        => new(id, codigo, nombre ?? "Curso " + codigo, seccion, periodo, docente);

    public static EstudianteExterno Est(string id, string cuenta, string email, string? nombre = null)
        => new(id, cuenta, nombre ?? "Nombre " + cuenta, email);

    public static InscripcionExterna Ins(string id, string curso, string estudiante, bool activa = true)
        => new(id, curso, estudiante, activa);

    public static InstantaneaCanvas Instantanea(
        IEnumerable<CursoExterno> cursos,
        IEnumerable<EstudianteExterno>? estudiantes = null,
        IEnumerable<InscripcionExterna>? inscripciones = null,
        string proveedor = Proveedor,
        string periodo = Periodo,
        bool completa = true,
        TotalesDeclarados? totales = null)
    {
        var c = cursos.ToList();
        var e = (estudiantes ?? []).ToList();
        var i = (inscripciones ?? []).ToList();
        return new InstantaneaCanvas(proveedor, periodo, new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc), completa,
            totales ?? new TotalesDeclarados(c.Count, e.Count, i.Count), c, e, i);
    }

    public static PlanSincronizacion Planificar(InstantaneaCanvas instantanea, EstadoLocalCanvas local, UmbralRetiro? umbral = null)
        => PlanificadorSincronizacion.Planificar(instantanea, local, umbral ?? UmbralPorDefecto);

    /// <summary>Lee una instantánea con el SIMULADOR real (archivos del repositorio).</summary>
    public static Task<InstantaneaCanvas> LeerSimuladorAsync(string ruta = CanvasSimulatorOptions.RutaDatosPorDefecto, string periodo = Periodo)
        => new SimulatedCanvasProvider(new CanvasSimulatorOptions { RutaDatos = ruta }, AppContext.BaseDirectory)
            .ObtenerInstantaneaAsync(periodo, CancellationToken.None);

    public static string Escenario(string nombre) => "simulators/data/canvas/escenarios/" + nombre;
}

/// <summary>Constructor mutable de un <see cref="EstadoLocalCanvas"/>.</summary>
internal sealed class Local
{
    public List<VinculoLocal> Vinculos { get; } = [];
    public List<AsignaturaLocal> Asignaturas { get; } = [];
    public List<DocenteLocal> Docentes { get; } = [new(Canvas.DocenteId, Canvas.DocenteEmail)];
    public List<EstudianteLocal> Estudiantes { get; } = [];
    public List<MatriculaLocal> Matriculas { get; } = [];

    public Local Asignatura(int id, string codigo = "IS1", string? idExterno = null, bool activa = true, string? nombre = null, string seccion = "A", string periodo = Canvas.Periodo)
    {
        Asignaturas.Add(new AsignaturaLocal(id, codigo, nombre ?? "Curso " + codigo, seccion, periodo, activa, Canvas.DocenteEmail));
        if (idExterno is not null)
        {
            Vinculos.Add(new VinculoLocal(TipoEntidadExterna.Asignatura, id, idExterno));
        }

        return this;
    }

    public Local Estudiante(int id, string cuenta, string email, string? idExterno = null, bool activo = true, string? nombre = null)
    {
        Estudiantes.Add(new EstudianteLocal(id, cuenta, nombre ?? "Nombre " + cuenta, email, activo));
        if (idExterno is not null)
        {
            Vinculos.Add(new VinculoLocal(TipoEntidadExterna.Estudiante, id, idExterno));
        }

        return this;
    }

    /// <summary>Matrícula; si <paramref name="idInscripcion"/> no es null, es ADMINISTRADA (con vínculo Matricula).</summary>
    public Local Matricula(int id, int asignaturaId, int estudianteId, EstadoMatricula estado = EstadoMatricula.Activa, string? idInscripcion = null)
    {
        Matriculas.Add(new MatriculaLocal(id, asignaturaId, estudianteId, estado, idInscripcion));
        if (idInscripcion is not null)
        {
            Vinculos.Add(new VinculoLocal(TipoEntidadExterna.Matricula, id, idInscripcion));
        }

        return this;
    }

    public Local Vinculo(TipoEntidadExterna tipo, int entidadId, string idExterno)
    {
        Vinculos.Add(new VinculoLocal(tipo, entidadId, idExterno));
        return this;
    }

    public EstadoLocalCanvas Build() => new(Vinculos.ToList(), Asignaturas.ToList(), Docentes.ToList(), Estudiantes.ToList(), Matriculas.ToList());

    public static implicit operator EstadoLocalCanvas(Local l) => l.Build();
}
