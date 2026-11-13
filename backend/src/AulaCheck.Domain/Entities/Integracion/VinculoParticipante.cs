using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;

namespace AulaCheck.Domain.Entities.Integracion;

/// <summary>
/// Vinculación manual (Fase 7) de un participante no identificado de una reunión virtual con un estudiante
/// (tabla <c>integracion.VinculosParticipante</c>, UNIQUE (<c>ReunionVirtualId</c>, <c>IdParticipanteExterno</c>)).
/// La hace el docente o el Administrador; en esta fase no se puede deshacer. Hoy las reuniones provienen de un
/// simulador (<c>ZoomSimulator</c>); no existe integración real con Zoom.
/// </summary>
public class VinculoParticipante : Entity
{
    /// <summary>Longitud máxima de <see cref="IdParticipanteExterno"/>.</summary>
    public const int IdParticipanteLongitudMaxima = 100;

    /// <summary>Constructor para EF Core.</summary>
    protected VinculoParticipante()
    {
    }

    /// <summary>Crea el vínculo. La fecha la fija el servidor (<c>TimeProvider</c>).</summary>
    /// <exception cref="ArgumentException">
    /// Si algún identificador no es positivo, el identificador del participante está vacío o supera
    /// <see cref="IdParticipanteLongitudMaxima"/> caracteres, o la fecha no es UTC.
    /// </exception>
    public VinculoParticipante(int reunionVirtualId, string idParticipanteExterno, int estudianteId, int usuarioId, DateTime fechaUtc)
    {
        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("La fecha del vínculo debe estar en UTC.", nameof(fechaUtc));
        }

        ReunionVirtualId = Guard.IdPositivo(reunionVirtualId, nameof(reunionVirtualId));
        IdParticipanteExterno = Guard.Texto(idParticipanteExterno, IdParticipanteLongitudMaxima, nameof(idParticipanteExterno));
        EstudianteId = Guard.IdPositivo(estudianteId, nameof(estudianteId));
        UsuarioId = Guard.IdPositivo(usuarioId, nameof(usuarioId));
        FechaUtc = fechaUtc;
    }

    /// <summary>Reunión virtual.</summary>
    public int ReunionVirtualId { get; private set; }

    /// <summary>Identificador del participante en el proveedor (dentro de la reunión).</summary>
    public string IdParticipanteExterno { get; private set; } = null!;

    /// <summary>Estudiante con el que se vinculó.</summary>
    public int EstudianteId { get; private set; }

    /// <summary>Usuario (docente o Administrador) que hizo la vinculación.</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Momento de la vinculación en UTC (hora del servidor).</summary>
    public DateTime FechaUtc { get; private set; }

    /// <summary>Reunión virtual.</summary>
    public ReunionVirtual ReunionVirtual { get; private set; } = null!;

    /// <summary>Estudiante. Relación unidireccional: el esquema académico no conoce a la integración.</summary>
    public Estudiante Estudiante { get; private set; } = null!;

    /// <summary>Usuario que hizo la vinculación.</summary>
    public Usuario Usuario { get; private set; } = null!;
}
