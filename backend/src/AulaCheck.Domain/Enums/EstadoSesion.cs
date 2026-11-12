namespace AulaCheck.Domain.Enums;

/// <summary>Ciclo de vida de una sesión de clase.</summary>
public enum EstadoSesion
{
    /// <summary>La sesión está planificada y aún no comienza.</summary>
    Programada = 1,

    /// <summary>La sesión se está impartiendo.</summary>
    EnCurso = 2,

    /// <summary>La sesión terminó, pero su asistencia aún no se ha calculado.</summary>
    Finalizada = 3,

    /// <summary>La asistencia de la sesión ya fue calculada por el motor de asistencia.</summary>
    Procesada = 4,

    /// <summary>La sesión se canceló antes de iniciarse (solo desde <see cref="Programada"/>). Es un estado final.</summary>
    Cancelada = 5,
}
