namespace AulaCheck.Domain.Enums;

/// <summary>
/// Anomalía detectada en un evento de participante (columna <c>integracion.EventosParticipante.Anomalia</c>).
/// En la base se guarda el <b>código</b> en MAYÚSCULAS_CON_GUION (p. ej. <c>INGRESO_REPETIDO</c>), no el nombre del
/// enum: la conversión está en <see cref="CodigosAnomaliaEvento"/>.
/// </summary>
/// <remarks>
/// Las cuatro primeras son anomalías de eventos <see cref="ResultadoEvento.Aceptado"/> (se recalculan en cada
/// reproceso). Las cuatro últimas son motivos de <see cref="ResultadoEvento.Rechazado"/> (no cambian).
/// </remarks>
public enum AnomaliaEvento
{
    /// <summary><c>INGRESO_REPETIDO</c>: un ingreso con el intervalo ya abierto; se ignora.</summary>
    IngresoRepetido = 1,

    /// <summary><c>SALIDA_SIN_ENTRADA</c>: una salida sin intervalo abierto; se ignora.</summary>
    SalidaSinEntrada = 2,

    /// <summary><c>AJUSTADO_AL_INICIO</c>: un evento anterior al inicio real; el intervalo empieza en el inicio real.</summary>
    AjustadoAlInicio = 3,

    /// <summary><c>AJUSTADO_AL_FIN</c>: un evento posterior al fin real; el intervalo termina en el fin real.</summary>
    AjustadoAlFin = 4,

    /// <summary><c>EVENTO_TARDIO</c>: rechazo; la sesión finalizó hace más que el margen de eventos tardíos.</summary>
    EventoTardio = 5,

    /// <summary><c>EVENTO_FUTURO</c>: rechazo; el evento es posterior a la hora del servidor.</summary>
    EventoFuturo = 6,

    /// <summary><c>FUERA_DE_HORARIO</c>: rechazo; el evento queda fuera de la ventana de la sesión.</summary>
    FueraDeHorario = 7,

    /// <summary><c>ASISTENCIA_PROCESADA</c>: rechazo; la asistencia de la sesión ya se procesó (Fase 8).</summary>
    AsistenciaProcesada = 8,
}
