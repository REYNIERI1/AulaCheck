using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Sesión de clase de una asignatura (tabla <c>academico.SesionesClase</c>). Define las reglas que usa el motor de
/// asistencia: tolerancia de llegada y porcentaje mínimo de conexión.
/// </summary>
public class SesionClase : Entity
{
    /// <summary>Tolerancia de llegada por defecto, en minutos.</summary>
    public const int ToleranciaPorDefecto = 10;

    /// <summary>Porcentaje mínimo de conexión por defecto.</summary>
    public const decimal PorcentajeMinimoPorDefecto = 75m;

    /// <summary>Constructor para EF Core.</summary>
    protected SesionClase()
    {
    }

    /// <summary>Crea una sesión en estado <see cref="EstadoSesion.Programada"/>.</summary>
    /// <exception cref="ArgumentException">Si el fin no es posterior al inicio o si la tolerancia o el porcentaje están fuera de rango.</exception>
    public SesionClase(
        int asignaturaId,
        string titulo,
        DateTime inicioProgramadoUtc,
        DateTime finProgramadoUtc,
        int toleranciaMinutos = ToleranciaPorDefecto,
        decimal porcentajeMinimo = PorcentajeMinimoPorDefecto)
    {
        if (finProgramadoUtc <= inicioProgramadoUtc)
        {
            throw new ArgumentException("El fin programado debe ser posterior al inicio programado.", nameof(finProgramadoUtc));
        }

        AsignaturaId = asignaturaId;
        Titulo = Guard.Texto(titulo, 150, nameof(titulo));
        InicioProgramadoUtc = inicioProgramadoUtc;
        FinProgramadoUtc = finProgramadoUtc;
        ToleranciaMinutos = Guard.Rango(toleranciaMinutos, 0, 60, nameof(toleranciaMinutos));
        PorcentajeMinimo = Guard.Rango(porcentajeMinimo, 0m, 100m, nameof(porcentajeMinimo));
        Estado = EstadoSesion.Programada;
    }

    /// <summary>Asignatura.</summary>
    public int AsignaturaId { get; private set; }

    /// <summary>Título de la sesión.</summary>
    public string Titulo { get; private set; } = null!;

    /// <summary>Inicio programado en UTC.</summary>
    public DateTime InicioProgramadoUtc { get; private set; }

    /// <summary>Fin programado en UTC (posterior al inicio).</summary>
    public DateTime FinProgramadoUtc { get; private set; }

    /// <summary>Inicio real en UTC.</summary>
    public DateTime? InicioRealUtc { get; private set; }

    /// <summary>Fin real en UTC.</summary>
    public DateTime? FinRealUtc { get; private set; }

    /// <summary>Estado de la sesión.</summary>
    public EstadoSesion Estado { get; private set; } = EstadoSesion.Programada;

    /// <summary>Minutos de tolerancia para considerar la llegada a tiempo (0–60).</summary>
    public int ToleranciaMinutos { get; private set; } = ToleranciaPorDefecto;

    /// <summary>Porcentaje mínimo de conexión para contar como presente (0–100).</summary>
    public decimal PorcentajeMinimo { get; private set; } = PorcentajeMinimoPorDefecto;

    /// <summary>Asignatura.</summary>
    public Asignatura Asignatura { get; private set; } = null!;

    /// <summary>Intervalos de conexión registrados (puede haber varios por estudiante).</summary>
    public ICollection<Participacion> Participaciones { get; private set; } = new List<Participacion>();

    /// <summary>Asistencias consolidadas (una por estudiante).</summary>
    public ICollection<Asistencia> Asistencias { get; private set; } = new List<Asistencia>();

    /// <summary>Cambia las reglas de asistencia de la sesión.</summary>
    /// <exception cref="ArgumentException">Si la tolerancia o el porcentaje están fuera de rango.</exception>
    public void ConfigurarReglas(int toleranciaMinutos, decimal porcentajeMinimo)
    {
        ToleranciaMinutos = Guard.Rango(toleranciaMinutos, 0, 60, nameof(toleranciaMinutos));
        PorcentajeMinimo = Guard.Rango(porcentajeMinimo, 0m, 100m, nameof(porcentajeMinimo));
    }

    /// <summary>Marca la sesión como iniciada.</summary>
    /// <exception cref="InvalidOperationException">Si la sesión no está programada.</exception>
    public void Iniciar(DateTime inicioRealUtc)
    {
        if (Estado != EstadoSesion.Programada)
        {
            throw new InvalidOperationException("Solo se puede iniciar una sesión programada.");
        }

        InicioRealUtc = inicioRealUtc;
        Estado = EstadoSesion.EnCurso;
    }

    /// <summary>Marca la sesión como finalizada.</summary>
    /// <exception cref="InvalidOperationException">Si la sesión no está en curso.</exception>
    /// <exception cref="ArgumentException">Si el fin real es anterior al inicio real.</exception>
    public void Finalizar(DateTime finRealUtc)
    {
        if (Estado != EstadoSesion.EnCurso)
        {
            throw new InvalidOperationException("Solo se puede finalizar una sesión en curso.");
        }

        if (InicioRealUtc is not null && finRealUtc < InicioRealUtc)
        {
            throw new ArgumentException("El fin real no puede ser anterior al inicio real.", nameof(finRealUtc));
        }

        FinRealUtc = finRealUtc;
        Estado = EstadoSesion.Finalizada;
    }

    /// <summary>Indica que el motor de asistencia ya calculó la asistencia de la sesión.</summary>
    /// <exception cref="InvalidOperationException">Si la sesión no ha finalizado.</exception>
    public void MarcarProcesada()
    {
        if (Estado is not (EstadoSesion.Finalizada or EstadoSesion.Procesada))
        {
            throw new InvalidOperationException("Solo se puede procesar una sesión finalizada.");
        }

        Estado = EstadoSesion.Procesada;
    }
}
