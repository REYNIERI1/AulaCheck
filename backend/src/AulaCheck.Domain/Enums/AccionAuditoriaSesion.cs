namespace AulaCheck.Domain.Enums;

/// <summary>Acción registrada en la auditoría de una sesión de clase (tabla <c>academico.AuditoriaSesiones</c>).</summary>
public enum AccionAuditoriaSesion
{
    /// <summary>La sesión se creó (individualmente o como parte de una recurrencia).</summary>
    Creada = 1,

    /// <summary>Se modificaron datos de la sesión (solo se registran los campos cambiados).</summary>
    Modificada = 2,

    /// <summary>La sesión pasó a <see cref="EstadoSesion.EnCurso"/>.</summary>
    Iniciada = 3,

    /// <summary>La sesión pasó a <see cref="EstadoSesion.Finalizada"/>.</summary>
    Finalizada = 4,

    /// <summary>La sesión pasó a <see cref="EstadoSesion.Cancelada"/>.</summary>
    Cancelada = 5,

    /// <summary>
    /// Fase 7: el docente o el Administrador vinculó a mano un participante no identificado de la reunión con un
    /// estudiante. Se persiste como <c>ParticipanteVinculado</c> (21 caracteres; la columna pasa a <c>nvarchar(30)</c>).
    /// </summary>
    ParticipanteVinculado = 6,

    /// <summary>Fase 8: se procesó la asistencia de la sesión (<c>Finalizada → Procesada</c>).</summary>
    AsistenciaProcesada = 7,

    /// <summary>Fase 8: se recalculó la asistencia de una sesión ya procesada (conserva los ajustes manuales).</summary>
    AsistenciaRecalculada = 8,
}
