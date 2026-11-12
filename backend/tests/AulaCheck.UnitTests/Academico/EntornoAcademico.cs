using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using AulaCheck.Pruebas.Compartido;
using AulaCheck.UnitTests.Seguridad;

namespace AulaCheck.UnitTests.Academico;

/// <summary>
/// Entorno de las pruebas unitarias de la gestión académica (Fase 4, parte B): almacén en memoria con dos docentes
/// (perfil 1 = usuario 10, perfil 2 = usuario 20), perfiles, reloj y loggers. Cada llamada a un servicio usa una
/// unidad nueva, como una petición nueva de la API.
/// </summary>
internal sealed class EntornoAcademico
{
    public const int Docente1 = 1;
    public const int Docente2 = 2;
    public const int UsuarioDocente1 = 10;
    public const int UsuarioDocente2 = 20;
    public const int UsuarioDocenteSinPerfil = 30;
    public const int UsuarioAdmin = 99;

    public static readonly DateTimeOffset Ahora = new(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);

    public EntornoAcademico()
    {
        Almacen.AgregarDocente(Docente1, UsuarioDocente1, "D-01", "Docente Uno", "d1@qa.aulacheck.test", "Informática");
        Almacen.AgregarDocente(Docente2, UsuarioDocente2, "D-02", "Docente Dos", "d2@qa.aulacheck.test");
        Perfiles.Docentes[UsuarioDocente1] = new PerfilDocente(Docente1, "D-01", "Informática");
        Perfiles.Docentes[UsuarioDocente2] = new PerfilDocente(Docente2, "D-02", null);
    }

    public AcademicoEnMemoria Almacen { get; } = new();

    public PerfilesFalsos Perfiles { get; } = new();

    public RelojFalso Reloj { get; } = new(Ahora);

    public LoggerCaptura<AsignaturasService> LogAsignaturas { get; } = new();

    public LoggerCaptura<EstudiantesService> LogEstudiantes { get; } = new();

    public LoggerCaptura<MatriculasService> LogMatriculas { get; } = new();

    public static Solicitante Admin => new(UsuarioAdmin, RolUsuario.Administrador);

    public static Solicitante DocenteUno => new(UsuarioDocente1, RolUsuario.Docente);

    public static Solicitante DocenteDos => new(UsuarioDocente2, RolUsuario.Docente);

    public static Solicitante DocenteSinPerfil => new(UsuarioDocenteSinPerfil, RolUsuario.Docente);

    public static Solicitante Estudiante => new(UsuarioDocente1, RolUsuario.Estudiante);

    public AsignaturasService Asignaturas()
    {
        var u = Almacen.NuevaUnidad();
        return new AsignaturasService(u, Perfiles, u, LogAsignaturas);
    }

    public EstudiantesService Estudiantes()
    {
        var u = Almacen.NuevaUnidad();
        return new EstudiantesService(u, u, LogEstudiantes);
    }

    public MatriculasService Matriculas()
    {
        var u = Almacen.NuevaUnidad();
        return new MatriculasService(u, u, u, Perfiles, u, Reloj, LogMatriculas);
    }

    public Asignatura Asignatura(string codigo = "PM1", int docente = Docente1, bool activa = true, string seccion = "A", string periodo = "2026-III")
        => Almacen.AgregarAsignatura(codigo, "Asignatura " + codigo, seccion, periodo, docente, activa);

    public Estudiante Alumno(string cuenta = "C-0001", bool activo = true, string? email = null)
        => Almacen.AgregarEstudiante(cuenta, "Estudiante " + cuenta, email ?? cuenta.ToLowerInvariant() + "@qa.aulacheck.test", activo);

    /// <summary>Indica si alguna llamada registrada empieza por <paramref name="prefijo"/>.</summary>
    public bool Llamo(string prefijo) => Almacen.Llamadas.Any(l => l.StartsWith(prefijo, StringComparison.Ordinal));

    /// <summary>Índice de la primera llamada que empieza por <paramref name="prefijo"/> (-1 si no hubo).</summary>
    public int Indice(string prefijo) => Almacen.Llamadas.FindIndex(l => l.StartsWith(prefijo, StringComparison.Ordinal));
}
