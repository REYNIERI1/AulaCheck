namespace AulaCheck.Domain.Enums;

/// <summary>Estado de la asistencia de un estudiante en una sesión de clase.</summary>
public enum EstadoAsistencia
{
    /// <summary>El estudiante asistió a tiempo.</summary>
    Presente = 1,

    /// <summary>El estudiante asistió, pero llegó tarde.</summary>
    Tarde = 2,

    /// <summary>El estudiante no asistió.</summary>
    Ausente = 3,

    /// <summary>El estudiante no asistió, pero la inasistencia está justificada.</summary>
    Justificado = 4,
}
