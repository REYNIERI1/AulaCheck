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

    /// <summary>Registra un evento recibido del proveedor.</summary>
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

    /// <summary>Reunión virtual.</summary>
    public ReunionVirtual ReunionVirtual { get; private set; } = null!;

    /// <summary>Estudiante identificado. Relación unidireccional: el esquema académico no conoce a la integración.</summary>
    public Estudiante? Estudiante { get; private set; }

    /// <summary>Asocia el evento con un estudiante de AulaCheck.</summary>
    public void IdentificarEstudiante(int estudianteId)
        => EstudianteId = Guard.IdPositivo(estudianteId, nameof(estudianteId));

    /// <summary>Marca el evento como procesado.</summary>
    public void MarcarProcesado(DateTime procesadoEnUtc) => ProcesadoEnUtc = procesadoEnUtc;
}
