using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Zoom;

/// <summary>Opciones de la ventana de eventos (vienen de <c>Sesiones:MinutosAnticipacionInicio</c> y
/// <c>Zoom:MargenEventosTardiosMinutos</c>).</summary>
/// <param name="MinutosAnticipacionInicio">Minutos antes del inicio real en que todavía se acepta un evento (60 por defecto).</param>
/// <param name="MargenEventosTardiosMinutos">Minutos después del fin real en que todavía se admite un lote (15 por defecto).</param>
public sealed record OpcionesVentanaEventos(int MinutosAnticipacionInicio, int MargenEventosTardiosMinutos);

/// <summary>Datos de la sesión que intervienen en la ventana.</summary>
/// <param name="Estado">Estado actual de la sesión.</param>
/// <param name="InicioRealUtc">Inicio real (obligatorio en <c>EnCurso</c>, <c>Finalizada</c> y <c>Procesada</c>).</param>
/// <param name="FinRealUtc">Fin real (obligatorio en <c>Finalizada</c> y <c>Procesada</c>).</param>
public sealed record SesionVentana(EstadoSesion Estado, DateTime? InicioRealUtc, DateTime? FinRealUtc);

/// <summary>Admisión de un lote completo (regla 2).</summary>
public enum AdmisionLote
{
    /// <summary>Se admite; cada evento se clasifica por su ventana (regla 4).</summary>
    Admitido = 1,

    /// <summary>
    /// El lote se acepta, pero <b>todos</b> sus eventos se guardan como rechazados con el mismo motivo
    /// (<c>EVENTO_TARDIO</c> o <c>ASISTENCIA_PROCESADA</c>). No se modifican las participaciones.
    /// </summary>
    RechazoGeneral = 2,

    /// <summary>422 <c>SESION_NO_ACTIVA</c>: sesión <c>Programada</c> o <c>Cancelada</c>; no se guarda nada.</summary>
    SesionNoActiva = 3,
}

/// <summary>Resultado de <see cref="ClasificadorVentana.EvaluarLote"/>.</summary>
/// <param name="Admision">Admisión del lote.</param>
/// <param name="MotivoRechazoGeneral">Motivo común si <see cref="AdmisionLote.RechazoGeneral"/>; si no, <c>null</c>.</param>
public sealed record EvaluacionLote(AdmisionLote Admision, AnomaliaEvento? MotivoRechazoGeneral);

/// <summary>Clasificación de un evento.</summary>
/// <param name="Resultado">Aceptado o rechazado.</param>
/// <param name="MotivoRechazo">Motivo si es rechazado (<c>EVENTO_TARDIO</c>, <c>EVENTO_FUTURO</c>,
/// <c>FUERA_DE_HORARIO</c>, <c>ASISTENCIA_PROCESADA</c>); <c>null</c> si es aceptado.</param>
public sealed record ClasificacionEvento(ResultadoEvento Resultado, AnomaliaEvento? MotivoRechazo)
{
    /// <summary>Evento aceptado.</summary>
    public static ClasificacionEvento Aceptado { get; } = new(ResultadoEvento.Aceptado, null);

    /// <summary>Evento rechazado con su motivo.</summary>
    public static ClasificacionEvento Rechazado(AnomaliaEvento motivo) => new(ResultadoEvento.Rechazado, motivo);
}

/// <summary>
/// Decide, de forma pura (la hora del servidor llega como parámetro), si se admite un lote (regla 2) y si cada
/// evento se acepta o se rechaza (regla 4). Las anomalías de los <b>aceptados</b> (<c>AJUSTADO_AL_INICIO</c>,
/// <c>AJUSTADO_AL_FIN</c>, <c>INGRESO_REPETIDO</c>, <c>SALIDA_SIN_ENTRADA</c>) no se deciden aquí: las calcula
/// <see cref="ConstructorIntervalos"/>, porque se recalculan en cada reproceso.
/// </summary>
public static class ClasificadorVentana
{
    /// <summary>Regla 2: admisión del lote según el estado de la sesión.</summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>Programada</c> o <c>Cancelada</c> → <see cref="AdmisionLote.SesionNoActiva"/>.</item>
    /// <item><c>EnCurso</c> → <see cref="AdmisionLote.Admitido"/>.</item>
    /// <item><c>Finalizada</c> y <c>ahora ≤ FinReal + margen</c> → <see cref="AdmisionLote.Admitido"/>; si no,
    /// <see cref="AdmisionLote.RechazoGeneral"/> con <c>EVENTO_TARDIO</c>.</item>
    /// <item><c>Procesada</c> (Fase 8, regla 12) → <see cref="AdmisionLote.RechazoGeneral"/> con
    /// <c>ASISTENCIA_PROCESADA</c>.</item>
    /// </list>
    /// </remarks>
    /// <exception cref="ArgumentException">Si faltan las horas reales que exige el estado, o las opciones son negativas.</exception>
    public static EvaluacionLote EvaluarLote(SesionVentana sesion, DateTime ahoraUtc, OpcionesVentanaEventos opciones)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ValidarOpciones(opciones);

        switch (sesion.Estado)
        {
            case EstadoSesion.Programada:
            case EstadoSesion.Cancelada:
                return new EvaluacionLote(AdmisionLote.SesionNoActiva, null);

            case EstadoSesion.EnCurso:
                ExigirInicio(sesion);
                return new EvaluacionLote(AdmisionLote.Admitido, null);

            case EstadoSesion.Finalizada:
                ExigirInicio(sesion);
                var fin = ExigirFin(sesion);
                return ahoraUtc <= fin.AddMinutes(opciones.MargenEventosTardiosMinutos)
                    ? new EvaluacionLote(AdmisionLote.Admitido, null)
                    : new EvaluacionLote(AdmisionLote.RechazoGeneral, AnomaliaEvento.EventoTardio);

            case EstadoSesion.Procesada:
                return new EvaluacionLote(AdmisionLote.RechazoGeneral, AnomaliaEvento.AsistenciaProcesada);

            default:
                throw new ArgumentException("Estado de sesión no válido.", nameof(sesion));
        }
    }

    /// <summary>Regla 4: clasifica un evento de un lote ya evaluado.</summary>
    /// <remarks>
    /// Orden de comprobación (el primero que se cumple decide):
    /// <list type="number">
    /// <item>Lote con <see cref="AdmisionLote.RechazoGeneral"/> → rechazado con ese motivo.</item>
    /// <item><c>ocurrido &gt; ahora</c> → <c>EVENTO_FUTURO</c>.</item>
    /// <item><c>ocurrido &lt; InicioReal − anticipación</c> → <c>FUERA_DE_HORARIO</c>.</item>
    /// <item>Sesión <c>Finalizada</c>, <c>Ingreso</c> y <c>ocurrido &gt; FinReal</c> → <c>FUERA_DE_HORARIO</c>.</item>
    /// <item>En otro caso, aceptado (un ingreso anterior al inicio o una salida posterior al fin se ajustan después,
    /// en <see cref="ConstructorIntervalos"/>).</item>
    /// </list>
    /// Los límites son inclusivos: un evento exactamente en <c>ahora</c>, en <c>InicioReal − anticipación</c> o un
    /// ingreso exactamente en <c>FinReal</c> se aceptan.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Si el lote es <see cref="AdmisionLote.SesionNoActiva"/>.</exception>
    /// <exception cref="ArgumentException">Si el tipo no está definido o faltan las horas reales.</exception>
    public static ClasificacionEvento Clasificar(
        EvaluacionLote lote,
        SesionVentana sesion,
        TipoEventoParticipante tipo,
        DateTime ocurridoEnUtc,
        DateTime ahoraUtc,
        OpcionesVentanaEventos opciones)
    {
        ArgumentNullException.ThrowIfNull(lote);
        ArgumentNullException.ThrowIfNull(sesion);
        ValidarOpciones(opciones);
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentException("Tipo de evento no válido.", nameof(tipo));
        }

        switch (lote.Admision)
        {
            case AdmisionLote.SesionNoActiva:
                throw new InvalidOperationException("La sesión no admite eventos.");
            case AdmisionLote.RechazoGeneral:
                return ClasificacionEvento.Rechazado(lote.MotivoRechazoGeneral
                    ?? throw new ArgumentException("Falta el motivo del rechazo general.", nameof(lote)));
            case AdmisionLote.Admitido:
                break;
            default:
                throw new ArgumentException("Admisión de lote no válida.", nameof(lote));
        }

        if (ocurridoEnUtc > ahoraUtc)
        {
            return ClasificacionEvento.Rechazado(AnomaliaEvento.EventoFuturo);
        }

        var inicio = ExigirInicio(sesion);
        if (ocurridoEnUtc < inicio.AddMinutes(-opciones.MinutosAnticipacionInicio))
        {
            return ClasificacionEvento.Rechazado(AnomaliaEvento.FueraDeHorario);
        }

        if (sesion.Estado is EstadoSesion.Finalizada or EstadoSesion.Procesada
            && tipo == TipoEventoParticipante.Ingreso
            && ocurridoEnUtc > ExigirFin(sesion))
        {
            return ClasificacionEvento.Rechazado(AnomaliaEvento.FueraDeHorario);
        }

        return ClasificacionEvento.Aceptado;
    }

    private static void ValidarOpciones(OpcionesVentanaEventos opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        if (opciones.MinutosAnticipacionInicio < 0 || opciones.MargenEventosTardiosMinutos < 0)
        {
            throw new ArgumentException("Las opciones de la ventana no pueden ser negativas.", nameof(opciones));
        }
    }

    private static DateTime ExigirInicio(SesionVentana sesion)
        => sesion.InicioRealUtc ?? throw new ArgumentException("La sesión no tiene inicio real.", nameof(sesion));

    private static DateTime ExigirFin(SesionVentana sesion)
        => sesion.FinRealUtc ?? throw new ArgumentException("La sesión no tiene fin real.", nameof(sesion));
}
