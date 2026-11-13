using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Integracion;

/// <summary>
/// Evento crudo de ingreso o salida de un participante, tal como lo envía el proveedor
/// (tabla <c>integracion.EventosParticipante</c>). La <see cref="ClaveIdempotencia"/> evita procesarlo dos veces.
/// Hoy los eventos provienen de un simulador (<c>ZoomSimulator</c>); no existe integración real con Zoom.
/// </summary>
public class EventoParticipante : Entity<long>
{
    /// <summary>Constructor para EF Core.</summary>
    protected EventoParticipante()
    {
    }

    /// <summary>
    /// Registra un evento recibido del proveedor. Nace <see cref="ResultadoEvento.Aceptado"/> y sin anomalía; para
    /// guardarlo como rechazado se llama a <see cref="Rechazar"/> antes de persistirlo.
    /// </summary>
    public EventoParticipante(
        int reunionVirtualId,
        string idParticipanteExterno,
        string nombreMostrado,
        string? email,
        TipoEventoParticipante tipoEvento,
        DateTime ocurridoEnUtc,
        DateTime recibidoEnUtc,
        string claveIdempotencia)
    {
        ReunionVirtualId = reunionVirtualId;
        IdParticipanteExterno = Guard.Texto(idParticipanteExterno, 100, nameof(idParticipanteExterno));
        NombreMostrado = Guard.Texto(nombreMostrado, 150, nameof(nombreMostrado));
        Email = Guard.TextoOpcional(email, 256, nameof(email));
        TipoEvento = Guard.Enum(tipoEvento, nameof(tipoEvento));
        OcurridoEnUtc = ocurridoEnUtc;
        RecibidoEnUtc = recibidoEnUtc;
        ClaveIdempotencia = Guard.Texto(claveIdempotencia, 200, nameof(claveIdempotencia));
    }

    /// <summary>Reunión virtual.</summary>
    public int ReunionVirtualId { get; private set; }

    /// <summary>Identificador del participante en el proveedor.</summary>
    public string IdParticipanteExterno { get; private set; } = null!;

    /// <summary>Nombre que mostró el participante.</summary>
    public string NombreMostrado { get; private set; } = null!;

    /// <summary>Correo informado por el proveedor (tal como llegó).</summary>
    public string? Email { get; private set; }

    /// <summary>Tipo de evento.</summary>
    public TipoEventoParticipante TipoEvento { get; private set; }

    /// <summary>Momento del evento en UTC (según el proveedor).</summary>
    public DateTime OcurridoEnUtc { get; private set; }

    /// <summary>Momento de recepción en UTC.</summary>
    public DateTime RecibidoEnUtc { get; private set; }

    /// <summary>Clave única que evita registrar el mismo evento dos veces.</summary>
    public string ClaveIdempotencia { get; private set; } = null!;

    /// <summary>Estudiante identificado, si se pudo asociar.</summary>
    public int? EstudianteId { get; private set; }

    /// <summary>Momento en que se procesó en UTC; <c>null</c> si está pendiente.</summary>
    public DateTime? ProcesadoEnUtc { get; private set; }

    /// <summary>
    /// Resultado de la ingesta (Fase 7). Por defecto <see cref="ResultadoEvento.Aceptado"/>, igual que el
    /// <c>DEFAULT 'Aceptado'</c> de la columna (los eventos demo anteriores a la Fase 7 quedan aceptados).
    /// </summary>
    public ResultadoEvento Resultado { get; private set; } = ResultadoEvento.Aceptado;

    /// <summary>
    /// Anomalía del evento (Fase 7), o <c>null</c>. En la base se guarda como código en MAYÚSCULAS_CON_GUION
    /// (ver <see cref="CodigosAnomaliaEvento"/>). En un rechazado es el motivo; en un aceptado se recalcula al
    /// reconstruir los intervalos.
    /// </summary>
    public AnomaliaEvento? Anomalia { get; private set; }

    /// <summary>Reunión virtual.</summary>
    public ReunionVirtual ReunionVirtual { get; private set; } = null!;

    /// <summary>Estudiante identificado. Relación unidireccional: el esquema académico no conoce a la integración.</summary>
    public Estudiante? Estudiante { get; private set; }

    /// <summary>Asocia el evento con un estudiante de AulaCheck.</summary>
    public void IdentificarEstudiante(int estudianteId)
        => EstudianteId = Guard.IdPositivo(estudianteId, nameof(estudianteId));

    /// <summary>Quita la asociación con el estudiante (el participante deja de estar identificado).</summary>
    public void QuitarIdentificacion() => EstudianteId = null;

    /// <summary>
    /// Marca el evento como <see cref="ResultadoEvento.Rechazado"/> con su motivo. Un rechazo es definitivo: el
    /// evento ya no participa en los intervalos y su anomalía no se recalcula.
    /// </summary>
    /// <exception cref="ArgumentException">Si el motivo no es un código de rechazo (<c>EVENTO_TARDIO</c>,
    /// <c>EVENTO_FUTURO</c>, <c>FUERA_DE_HORARIO</c>, <c>ASISTENCIA_PROCESADA</c>).</exception>
    /// <exception cref="InvalidOperationException">Si el evento ya estaba rechazado.</exception>
    public void Rechazar(AnomaliaEvento motivo)
    {
        Guard.Enum(motivo, nameof(motivo));
        if (!CodigosAnomaliaEvento.EsMotivoDeRechazo(motivo))
        {
            throw new ArgumentException($"La anomalía '{motivo}' no es un motivo de rechazo.", nameof(motivo));
        }

        if (Resultado == ResultadoEvento.Rechazado)
        {
            throw new InvalidOperationException("El evento ya está rechazado.");
        }

        Resultado = ResultadoEvento.Rechazado;
        Anomalia = motivo;
    }

    /// <summary>
    /// Fija (o quita, con <c>null</c>) la anomalía de un evento <see cref="ResultadoEvento.Aceptado"/>. Se usa al
    /// recalcular los intervalos.
    /// </summary>
    /// <exception cref="ArgumentException">Si la anomalía no es propia de un aceptado (<c>INGRESO_REPETIDO</c>,
    /// <c>SALIDA_SIN_ENTRADA</c>, <c>AJUSTADO_AL_INICIO</c>, <c>AJUSTADO_AL_FIN</c>).</exception>
    /// <exception cref="InvalidOperationException">Si el evento está rechazado.</exception>
    public void MarcarAnomalia(AnomaliaEvento? anomalia)
    {
        if (anomalia is not null)
        {
            Guard.Enum(anomalia.Value, nameof(anomalia));
            if (!CodigosAnomaliaEvento.EsAnomaliaDeAceptado(anomalia.Value))
            {
                throw new ArgumentException($"La anomalía '{anomalia}' no corresponde a un evento aceptado.", nameof(anomalia));
            }
        }

        if (Resultado != ResultadoEvento.Aceptado)
        {
            throw new InvalidOperationException("Solo se puede marcar la anomalía de un evento aceptado.");
        }

        Anomalia = anomalia;
    }

    /// <summary>Marca el evento como procesado.</summary>
    public void MarcarProcesado(DateTime procesadoEnUtc) => ProcesadoEnUtc = procesadoEnUtc;
}
