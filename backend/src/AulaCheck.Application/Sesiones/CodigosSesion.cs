namespace AulaCheck.Application.Sesiones;

/// <summary>Códigos estables de los errores de la Fase 6 (extensión <c>codigo</c> del ProblemDetails).</summary>
public static class CodigosSesion
{
    /// <summary>409: la sesión se solapa con otra no cancelada del mismo docente.</summary>
    public const string ConflictoHorario = "CONFLICTO_HORARIO";

    /// <summary>409: no se obtuvo a tiempo el bloqueo del docente (reintentable).</summary>
    public const string OperacionConcurrente = "OPERACION_CONCURRENTE";

    /// <summary>409: la transición no está permitida desde el estado actual.</summary>
    public const string TransicionNoPermitida = "TRANSICION_NO_PERMITIDA";

    /// <summary>409: solo se editan sesiones programadas.</summary>
    public const string SesionNoEditable = "SESION_NO_EDITABLE";

    /// <summary>409: el docente ya tiene otra sesión en curso.</summary>
    public const string DocenteConSesionEnCurso = "DOCENTE_CON_SESION_EN_CURSO";

    /// <summary>422: fuera de la ventana de inicio.</summary>
    public const string FueraDeVentana = "FUERA_DE_VENTANA";

    /// <summary>422: la asignatura está inactiva.</summary>
    public const string AsignaturaInactiva = "ASIGNATURA_INACTIVA";

    /// <summary>422: el inicio programado no es futuro.</summary>
    public const string InicioEnPasado = "INICIO_EN_PASADO";

    /// <summary>422: hora local inexistente o ambigua por un cambio de horario.</summary>
    public const string HoraLocalInvalida = "HORA_LOCAL_INVALIDA";

    /// <summary>422: la recurrencia generaría más sesiones de las permitidas.</summary>
    public const string LimiteRecurrencia = "LIMITE_RECURRENCIA";

    /// <summary>Nombre de la extensión con el estado actual de la sesión.</summary>
    public const string ExtensionEstadoActual = "estadoActual";
}
