namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Consultas académicas de solo lectura, filtradas por el usuario autenticado.</summary>
public interface IConsultasAcademicas
{
    /// <summary>Asignaturas que imparte el docente asociado al usuario (vacía si no tiene perfil de docente).</summary>
    Task<IReadOnlyList<AsignaturaDocente>> ListarAsignaturasDelDocenteAsync(int usuarioId, CancellationToken cancellationToken = default);

    /// <summary>Matrículas del estudiante asociado al usuario (vacía si no tiene ficha de estudiante).</summary>
    Task<IReadOnlyList<MatriculaEstudiante>> ListarMatriculasDelEstudianteAsync(int usuarioId, CancellationToken cancellationToken = default);
}

/// <summary>Asignatura de un docente, con el número de estudiantes con matrícula activa.</summary>
public sealed record AsignaturaDocente(
    int Id,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    int EstudiantesMatriculados);

/// <summary>Matrícula de un estudiante.</summary>
public sealed record MatriculaEstudiante(
    int AsignaturaId,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    string Estado);
