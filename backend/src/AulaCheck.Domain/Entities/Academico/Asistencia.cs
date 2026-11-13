using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Asistencia consolidada de un estudiante en una sesión (tabla <c>academico.Asistencias</c>); hay una sola por
/// sesión y estudiante. La calcula el motor de asistencia y el docente puede ajustarla manualmente.
/// </summary>
public class Asistencia : Entity
{
    /// <summary>Longitud máxima de la observación y del motivo de un ajuste.</summary>
    public const int LongitudMaximaTexto = 500;

    /// <summary>Constructor para EF Core.</summary>
    protected Asistencia()
    {
    }

    /// <summary>Crea la asistencia calculada de un estudiante en una sesión.</summary>
    /// <exception cref="ArgumentException">Si algún valor está fuera de rango.</exception>
    public Asistencia(
        int sesionClaseId,
        int estudianteId,
        EstadoAsistencia estado,
        DateTime? primeraEntradaUtc,
        DateTime? ultimaSalidaUtc,
        decimal minutosConectado,
        decimal porcentajeConexion,
        int numeroReconexiones,
        DateTime calculadoEnUtc,
        string? observacion = null)
    {
        SesionClaseId = sesionClaseId;
        EstudianteId = estudianteId;
        Estado = Guard.Enum(estado, nameof(estado));
        PrimeraEntradaUtc = primeraEntradaUtc;
        UltimaSalidaUtc = ultimaSalidaUtc;
        MinutosConectado = Guard.Rango(minutosConectado, 0m, 99999.99m, nameof(minutosConectado));
        PorcentajeConexion = Guard.Rango(porcentajeConexion, 0m, 100m, nameof(porcentajeConexion));
        NumeroReconexiones = Guard.Rango(numeroReconexiones, 0, int.MaxValue, nameof(numeroReconexiones));
        CalculadoEnUtc = calculadoEnUtc;
        Observacion = Guard.TextoOpcional(observacion, LongitudMaximaTexto, nameof(observacion));
        EsAjusteManual = false;
    }

    /// <summary>Sesión de clase.</summary>
    public int SesionClaseId { get; private set; }

    /// <summary>Estudiante.</summary>
    public int EstudianteId { get; private set; }

    /// <summary>Estado de asistencia.</summary>
    public EstadoAsistencia Estado { get; private set; }

    /// <summary>Primera entrada del estudiante en UTC.</summary>
    public DateTime? PrimeraEntradaUtc { get; private set; }

    /// <summary>Última salida del estudiante en UTC.</summary>
    public DateTime? UltimaSalidaUtc { get; private set; }

    /// <summary>Minutos totales conectado (suma de intervalos, ≥ 0).</summary>
    public decimal MinutosConectado { get; private set; }

    /// <summary>Porcentaje de conexión respecto a la duración de la sesión (0–100).</summary>
    public decimal PorcentajeConexion { get; private set; }

    /// <summary>Número de reconexiones (≥ 0).</summary>
    public int NumeroReconexiones { get; private set; }

    /// <summary>Indica si el estado fue ajustado manualmente por un docente.</summary>
    public bool EsAjusteManual { get; private set; }

    /// <summary>Observación libre.</summary>
    public string? Observacion { get; private set; }

    /// <summary>Momento del cálculo en UTC.</summary>
    public DateTime CalculadoEnUtc { get; private set; }

    /// <summary>Sesión de clase.</summary>
    public SesionClase SesionClase { get; private set; } = null!;

    /// <summary>Estudiante.</summary>
    public Estudiante Estudiante { get; private set; } = null!;

    /// <summary>Historial de ajustes manuales (auditoría).</summary>
    public ICollection<AjusteAsistencia> Ajustes { get; private set; } = new List<AjusteAsistencia>();

    /// <summary>Máximo de <see cref="MinutosConectado"/> (columna <c>decimal(7,2)</c>).</summary>
    public const decimal MinutosMaximos = 99999.99m;

    /// <summary>
    /// Fase 8: aplica un cálculo del motor de asistencia. Si la fila tiene un ajuste manual, conserva
    /// <see cref="Estado"/> y <see cref="EsAjusteManual"/> y solo actualiza las métricas. <see cref="CalculadoEnUtc"/>
    /// solo cambia si cambió algún valor (recálculo idempotente). Se valida todo antes de asignar nada.
    /// </summary>
    /// <returns><c>true</c> si cambió algún valor.</returns>
    /// <exception cref="ArgumentException">Si algún valor está fuera de rango.</exception>
    public bool AplicarCalculo(
        EstadoAsistencia estadoCalculado,
        DateTime? primeraEntradaUtc,
        DateTime? ultimaSalidaUtc,
        decimal minutosConectado,
        decimal porcentajeConexion,
        int numeroReconexiones,
        DateTime calculadoEnUtc)
    {
        Guard.Enum(estadoCalculado, nameof(estadoCalculado));
        Guard.Rango(minutosConectado, 0m, MinutosMaximos, nameof(minutosConectado));
        Guard.Rango(porcentajeConexion, 0m, 100m, nameof(porcentajeConexion));
        Guard.Rango(numeroReconexiones, 0, int.MaxValue, nameof(numeroReconexiones));

        var estado = EsAjusteManual ? Estado : estadoCalculado;
        var cambia = Estado != estado
            || PrimeraEntradaUtc != primeraEntradaUtc
            || UltimaSalidaUtc != ultimaSalidaUtc
            || MinutosConectado != minutosConectado
            || PorcentajeConexion != porcentajeConexion
            || NumeroReconexiones != numeroReconexiones;
        if (!cambia)
        {
            return false;
        }

        Estado = estado;
        PrimeraEntradaUtc = primeraEntradaUtc;
        UltimaSalidaUtc = ultimaSalidaUtc;
        MinutosConectado = minutosConectado;
        PorcentajeConexion = porcentajeConexion;
        NumeroReconexiones = numeroReconexiones;
        CalculadoEnUtc = calculadoEnUtc;
        return true;
    }

    /// <summary>
    /// Cambia manualmente el estado de la asistencia y deja constancia en <see cref="Ajustes"/>.
    /// </summary>
    /// <param name="nuevo">Nuevo estado.</param>
    /// <param name="motivo">Motivo del ajuste (obligatorio, máximo 500 caracteres).</param>
    /// <param name="usuarioId">Usuario que realiza el ajuste.</param>
    /// <param name="fechaUtc">Momento del ajuste en UTC; si se omite, se usa la hora actual.</param>
    /// <returns>El ajuste registrado.</returns>
    /// <exception cref="ArgumentException">Si falta el motivo, el estado no es válido o es igual al actual, o el usuario no es válido.</exception>
    public AjusteAsistencia AjustarManualmente(EstadoAsistencia nuevo, string motivo, int usuarioId, DateTime? fechaUtc = null)
    {
        Guard.Enum(nuevo, nameof(nuevo));
        var motivoValido = Guard.Texto(motivo, LongitudMaximaTexto, nameof(motivo));
        Guard.IdPositivo(usuarioId, nameof(usuarioId));
        if (nuevo == Estado)
        {
            throw new ArgumentException("El nuevo estado es igual al estado actual.", nameof(nuevo));
        }

        var ajuste = new AjusteAsistencia(this, Estado, nuevo, motivoValido, usuarioId, fechaUtc ?? DateTime.UtcNow);
        Ajustes.Add(ajuste);
        Estado = nuevo;
        EsAjusteManual = true;
        return ajuste;
    }
}
