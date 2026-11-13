namespace AulaCheck.Application.Asistencia;

/// <summary>Códigos estables de la Fase 8 (extensión <c>codigo</c> del ProblemDetails, advertencias y explicaciones).</summary>
public static class CodigosAsistencia
{
    /// <summary>422: todavía no terminó el margen de eventos tardíos (<c>FinReal + Zoom:MargenEventosTardiosMinutos</c>).</summary>
    public const string MargenEventosPendiente = "MARGEN_EVENTOS_PENDIENTE";

    /// <summary>422: una sesión corta solo la procesa el Administrador.</summary>
    public const string SesionCortaRequiereAdministrador = "SESION_CORTA_REQUIERE_ADMINISTRADOR";

    /// <summary>422: una sesión corta exige <c>confirmarSesionCorta: true</c>.</summary>
    public const string SesionCortaRequiereConfirmacion = "SESION_CORTA_REQUIERE_CONFIRMACION";

    /// <summary>422: la vista previa exige una sesión <c>Finalizada</c> o <c>Procesada</c>.</summary>
    public const string SesionNoFinalizada = "SESION_NO_FINALIZADA";

    /// <summary>422: la operación exige una sesión <c>Procesada</c>.</summary>
    public const string SesionNoProcesada = "SESION_NO_PROCESADA";

    /// <summary>422: el ajuste manual pide el mismo estado que el actual.</summary>
    public const string EstadoSinCambio = "ESTADO_SIN_CAMBIO";

    /// <summary>Extensión del 422 <c>MARGEN_EVENTOS_PENDIENTE</c>: instante UTC desde el que se puede procesar.</summary>
    public const string ExtensionDisponibleDesde = "disponibleDesdeUtc";

    /// <summary>Explicación: sin ningún intervalo de conexión dentro de la ventana real.</summary>
    public const string SinConexion = "SIN_CONEXION";

    /// <summary>Explicación: porcentaje de conexión menor que el mínimo de la sesión.</summary>
    public const string PorcentajeInsuficiente = "PORCENTAJE_INSUFICIENTE";

    /// <summary>Explicación: primera entrada después del inicio real más la tolerancia.</summary>
    public const string LlegadaTardia = "LLEGADA_TARDIA";

    /// <summary>Explicación: cumple el porcentaje y llegó dentro de la tolerancia.</summary>
    public const string Cumple = "CUMPLE";

    /// <summary>Explicación: la sesión no tuvo duración real (inicio real igual al fin real).</summary>
    public const string SesionSinDuracion = "SESION_SIN_DURACION";

    /// <summary>Explicación: el estado vigente lo fijó un ajuste manual.</summary>
    public const string AjusteManual = "AJUSTE_MANUAL";
}
