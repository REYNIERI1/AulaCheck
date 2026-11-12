using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Entrada de auditoría de una sesión de clase (tabla <c>academico.AuditoriaSesiones</c>). Es inmutable: solo se
/// agregan entradas. El <see cref="Detalle"/> es JSON sin datos personales (nunca tokens, contraseñas, hashes,
/// correos ni números de cuenta).
/// </summary>
public class AuditoriaSesion : Entity<long>
{
    /// <summary>Longitud máxima del detalle JSON, en caracteres.</summary>
    public const int DetalleLongitudMaxima = 4000;

    /// <summary>Constructor para EF Core.</summary>
    protected AuditoriaSesion()
    {
    }

    /// <summary>Crea una entrada de auditoría. La fecha la fija el servidor (<c>TimeProvider</c>).</summary>
    /// <exception cref="ArgumentException">
    /// Si la sesión o el usuario no son positivos, la acción no está definida, la fecha no es UTC o el detalle supera
    /// <see cref="DetalleLongitudMaxima"/> caracteres.
    /// </exception>
    public AuditoriaSesion(int sesionClaseId, AccionAuditoriaSesion accion, int usuarioId, DateTime fechaUtc, string? detalle = null)
    {
        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("La fecha de auditoría debe estar en UTC.", nameof(fechaUtc));
        }

        SesionClaseId = Guard.IdPositivo(sesionClaseId, nameof(sesionClaseId));
        Accion = Guard.Enum(accion, nameof(accion));
        UsuarioId = Guard.IdPositivo(usuarioId, nameof(usuarioId));
        FechaUtc = fechaUtc;
        Detalle = Guard.TextoOpcional(detalle, DetalleLongitudMaxima, nameof(detalle));
    }

    /// <summary>Sesión auditada.</summary>
    public int SesionClaseId { get; private set; }

    /// <summary>Acción registrada.</summary>
    public AccionAuditoriaSesion Accion { get; private set; }

    /// <summary>Usuario que hizo la operación.</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Momento de la operación en UTC (hora del servidor).</summary>
    public DateTime FechaUtc { get; private set; }

    /// <summary>Detalle en JSON (valores iniciales, campos cambiados, motivo u hora real), o <c>null</c>.</summary>
    public string? Detalle { get; private set; }

    /// <summary>Sesión auditada.</summary>
    public SesionClase SesionClase { get; private set; } = null!;

    /// <summary>Usuario que hizo la operación.</summary>
    public Usuario Usuario { get; private set; } = null!;
}
