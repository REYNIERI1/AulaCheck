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
}
