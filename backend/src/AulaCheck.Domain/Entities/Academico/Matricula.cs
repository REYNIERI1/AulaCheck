using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>Matrícula de un estudiante en una asignatura (tabla <c>academico.Matriculas</c>).</summary>
public class Matricula : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Matricula()
    {
    }

    /// <summary>Crea una matrícula activa.</summary>
    public Matricula(int asignaturaId, int estudianteId, DateTime fechaMatriculaUtc)
    {
        AsignaturaId = asignaturaId;
        EstudianteId = estudianteId;
        FechaMatriculaUtc = fechaMatriculaUtc;
        Estado = EstadoMatricula.Activa;
    }

    /// <summary>Asignatura.</summary>
    public int AsignaturaId { get; private set; }

    /// <summary>Estudiante.</summary>
    public int EstudianteId { get; private set; }

    /// <summary>Estado de la matrícula.</summary>
    public EstadoMatricula Estado { get; private set; } = EstadoMatricula.Activa;

    /// <summary>Fecha de matrícula en UTC.</summary>
    public DateTime FechaMatriculaUtc { get; private set; }

    /// <summary>Asignatura.</summary>
    public Asignatura Asignatura { get; private set; } = null!;

    /// <summary>Estudiante.</summary>
    public Estudiante Estudiante { get; private set; } = null!;

    /// <summary>Marca la matrícula como retirada (se conserva el historial).</summary>
    public void Retirar() => Estado = EstadoMatricula.Retirada;

    /// <summary>Reactiva una matrícula retirada.</summary>
    public void Reactivar() => Estado = EstadoMatricula.Activa;

    /// <summary>Cambia el estado de la matrícula (retirar o reactivar). Es idempotente.</summary>
    /// <exception cref="ArgumentException">Si el estado no es un valor definido.</exception>
    public void CambiarEstado(EstadoMatricula estado) => Estado = Guard.Enum(estado, nameof(estado));
}
