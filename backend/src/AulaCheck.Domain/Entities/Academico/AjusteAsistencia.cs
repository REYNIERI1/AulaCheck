using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Registro de auditoría de un cambio manual de asistencia (tabla <c>academico.AjustesAsistencia</c>).
/// Se crea solo mediante <see cref="Asistencia.AjustarManualmente"/>.
/// </summary>
public class AjusteAsistencia : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected AjusteAsistencia()
    {
    }

    internal AjusteAsistencia(
        Asistencia asistencia,
        EstadoAsistencia estadoAnterior,
        EstadoAsistencia estadoNuevo,
        string motivo,
        int usuarioId,
        DateTime fechaUtc)
    {
        Asistencia = asistencia;
        AsistenciaId = asistencia.Id;
        EstadoAnterior = estadoAnterior;
        EstadoNuevo = estadoNuevo;
        Motivo = motivo;
        UsuarioId = usuarioId;
        FechaUtc = fechaUtc;
    }

    /// <summary>Asistencia ajustada.</summary>
    public int AsistenciaId { get; private set; }

    /// <summary>Estado antes del ajuste.</summary>
    public EstadoAsistencia EstadoAnterior { get; private set; }

    /// <summary>Estado después del ajuste.</summary>
    public EstadoAsistencia EstadoNuevo { get; private set; }

    /// <summary>Motivo del ajuste (obligatorio).</summary>
    public string Motivo { get; private set; } = null!;

    /// <summary>Usuario que hizo el ajuste.</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Momento del ajuste en UTC.</summary>
    public DateTime FechaUtc { get; private set; }

    /// <summary>Asistencia ajustada.</summary>
    public Asistencia Asistencia { get; private set; } = null!;

    /// <summary>Usuario que hizo el ajuste.</summary>
    public Usuario Usuario { get; private set; } = null!;
}
