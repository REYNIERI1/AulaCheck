using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Academico;

namespace AulaCheck.Domain.Entities.Integracion;

/// <summary>
/// Reunión virtual en la que se imparte una sesión de clase (tabla <c>integracion.ReunionesVirtuales</c>).
/// Hoy el proveedor es un simulador (p. ej. <c>ZoomSimulator</c>); no existe integración real con Zoom.
/// </summary>
public class ReunionVirtual : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected ReunionVirtual()
    {
    }

    /// <summary>Registra la reunión virtual de una sesión.</summary>
    public ReunionVirtual(int sesionClaseId, string proveedor, string idReunionExterna, DateTime creadaEnUtc)
    {
        SesionClaseId = sesionClaseId;
        Proveedor = Guard.Texto(proveedor, 30, nameof(proveedor));
        IdReunionExterna = Guard.Texto(idReunionExterna, 100, nameof(idReunionExterna));
        CreadaEnUtc = creadaEnUtc;
    }

    /// <summary>Sesión de clase (una reunión por sesión).</summary>
    public int SesionClaseId { get; private set; }

    /// <summary>Proveedor (hoy, un simulador como <c>ZoomSimulator</c>).</summary>
    public string Proveedor { get; private set; } = null!;

    /// <summary>Identificador de la reunión en el proveedor.</summary>
    public string IdReunionExterna { get; private set; } = null!;

    /// <summary>Momento de registro en UTC.</summary>
    public DateTime CreadaEnUtc { get; private set; }

    /// <summary>Sesión de clase. La relación es unidireccional: el esquema académico no conoce a la integración.</summary>
    public SesionClase SesionClase { get; private set; } = null!;

    /// <summary>Eventos crudos recibidos del proveedor.</summary>
    public ICollection<EventoParticipante> Eventos { get; private set; } = new List<EventoParticipante>();
}
