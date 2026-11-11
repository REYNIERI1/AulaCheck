namespace AulaCheck.Domain.Enums;

/// <summary>Estado de la matrícula de un estudiante en una asignatura.</summary>
public enum EstadoMatricula
{
    /// <summary>El estudiante cursa la asignatura.</summary>
    Activa = 1,

    /// <summary>El estudiante se retiró de la asignatura (se conserva su historial).</summary>
    Retirada = 2,
}
