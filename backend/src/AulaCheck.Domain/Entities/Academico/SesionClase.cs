using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Sesión de clase de una asignatura (tabla <c>academico.SesionesClase</c>). Define las reglas que usa el motor de
/// asistencia: tolerancia de llegada y porcentaje mínimo de conexión.
/// </summary>
/// <remarks>
/// Las reglas que dependen de la hora del servidor (inicio en el pasado, ventana de inicio) no se validan aquí: las
/// aplica el servicio de aplicación con <c>TimeProvider</c>.
/// </remarks>
public class SesionClase : Entity
{
    /// <summary>Tolerancia de llegada por defecto, en minutos.</summary>
    public const int ToleranciaPorDefecto = 10;

    /// <summary>Porcentaje mínimo de conexión por defecto.</summary>
    public const decimal PorcentajeMinimoPorDefecto = 75m;

    /// <summary>Duración mínima de una sesión, en minutos.</summary>
    public const int DuracionMinimaMinutos = 15;

    /// <summary>Duración máxima de una sesión, en minutos.</summary>
    public const int DuracionMaximaMinutos = 480;

    /// <summary>Longitud máxima del título.</summary>
    public const int TituloLongitudMaxima = 150;

    /// <summary>Constructor para EF Core.</summary>
    protected SesionClase()
    {
    }

    /// <summary>
    /// Crea una sesión en estado <see cref="EstadoSesion.Programada"/>. La tolerancia y el porcentaje son los valores
    /// <b>efectivos</b> ya resueltos (propios o copiados de los predeterminados de la asignatura).
    /// </summary>
    /// <param name="asignaturaId">Asignatura.</param>
    /// <param name="titulo">Título (obligatorio, hasta 150 caracteres).</param>
    /// <param name="inicioProgramadoUtc">Inicio programado en UTC.</param>
    /// <param name="finProgramadoUtc">Fin programado en UTC.</param>
    /// <param name="toleranciaMinutos">Tolerancia efectiva (0–60).</param>
    /// <param name="porcentajeMinimo">Porcentaje mínimo efectivo (0–100, a lo sumo 2 decimales).</param>
    /// <param name="parametrosPersonalizados"><c>true</c> si el cliente envió al menos uno de los dos parámetros.</param>
    /// <param name="serieId">Serie de recurrencia a la que pertenece, o <c>null</c> si es una sesión individual.</param>
    /// <exception cref="ArgumentException">
    /// Si el fin no es posterior al inicio, la duración no está entre 15 y 480 minutos, el título falta o es demasiado
    /// largo, la tolerancia o el porcentaje están fuera de rango, o la serie es <see cref="Guid.Empty"/>.
    /// </exception>
    public SesionClase(
        int asignaturaId,
        string titulo,
        DateTime inicioProgramadoUtc,
        DateTime finProgramadoUtc,
        int toleranciaMinutos = ToleranciaPorDefecto,
        decimal porcentajeMinimo = PorcentajeMinimoPorDefecto,
        bool parametrosPersonalizados = false,
        Guid? serieId = null)
    {
        ValidarHorario(inicioProgramadoUtc, finProgramadoUtc);
        if (serieId == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la serie no puede estar vacío.", nameof(serieId));
        }

        AsignaturaId = asignaturaId;
        Titulo = Guard.Texto(titulo, TituloLongitudMaxima, nameof(titulo));
        InicioProgramadoUtc = inicioProgramadoUtc;
        FinProgramadoUtc = finProgramadoUtc;
        ToleranciaMinutos = ValidarTolerancia(toleranciaMinutos);
        PorcentajeMinimo = ValidarPorcentaje(porcentajeMinimo);
        ParametrosPersonalizados = parametrosPersonalizados;
        SerieId = serieId;
        Estado = EstadoSesion.Programada;
    }

    /// <summary>Asignatura.</summary>
    public int AsignaturaId { get; private set; }

    /// <summary>Título de la sesión.</summary>
    public string Titulo { get; private set; } = null!;

    /// <summary>Inicio programado en UTC.</summary>
    public DateTime InicioProgramadoUtc { get; private set; }

    /// <summary>Fin programado en UTC (posterior al inicio; duración entre 15 y 480 minutos).</summary>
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

    /// <summary>
    /// Indica si la tolerancia o el porcentaje los indicó el cliente (<c>true</c>) o se copiaron de los
    /// predeterminados de la asignatura (<c>false</c>).
    /// </summary>
    public bool ParametrosPersonalizados { get; private set; }

    /// <summary>Serie de recurrencia que agrupa la sesión, o <c>null</c> si se creó individualmente.</summary>
    public Guid? SerieId { get; private set; }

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
        var tolerancia = ValidarTolerancia(toleranciaMinutos);
        var porcentaje = ValidarPorcentaje(porcentajeMinimo);

        ToleranciaMinutos = tolerancia;
        PorcentajeMinimo = porcentaje;
    }

    /// <summary>
    /// Edita una sesión programada. La tolerancia y el porcentaje son los valores efectivos ya resueltos. Se validan
    /// todos los valores antes de asignar ninguno.
    /// </summary>
    /// <returns>
    /// Los campos que cambiaron efectivamente, en orden fijo (<c>titulo</c>, <c>inicioProgramadoUtc</c>,
    /// <c>finProgramadoUtc</c>, <c>toleranciaMinutos</c>, <c>porcentajeMinimo</c>, <c>parametrosPersonalizados</c>).
    /// Una lista vacía indica que no hubo cambios (no se audita).
    /// </returns>
    /// <exception cref="InvalidOperationException">Si la sesión no está en <see cref="EstadoSesion.Programada"/>.</exception>
    /// <exception cref="ArgumentException">Si algún valor no cumple las mismas reglas que el constructor.</exception>
    public IReadOnlyList<CambioSesion> Reprogramar(
        string titulo,
        DateTime inicioProgramadoUtc,
        DateTime finProgramadoUtc,
        int toleranciaMinutos,
        decimal porcentajeMinimo,
        bool parametrosPersonalizados)
    {
        if (Estado != EstadoSesion.Programada)
        {
            throw new InvalidOperationException("Solo se puede editar una sesión programada.");
        }

        ValidarHorario(inicioProgramadoUtc, finProgramadoUtc);
        var tituloValidado = Guard.Texto(titulo, TituloLongitudMaxima, nameof(titulo));
        var tolerancia = ValidarTolerancia(toleranciaMinutos);
        var porcentaje = ValidarPorcentaje(porcentajeMinimo);

        var cambios = new List<CambioSesion>();
        if (!string.Equals(Titulo, tituloValidado, StringComparison.Ordinal))
        {
            cambios.Add(new CambioSesion("titulo", Titulo, tituloValidado));
        }

        if (InicioProgramadoUtc != inicioProgramadoUtc)
        {
            cambios.Add(new CambioSesion("inicioProgramadoUtc", InicioProgramadoUtc, inicioProgramadoUtc));
        }

        if (FinProgramadoUtc != finProgramadoUtc)
        {
            cambios.Add(new CambioSesion("finProgramadoUtc", FinProgramadoUtc, finProgramadoUtc));
        }

        if (ToleranciaMinutos != tolerancia)
        {
            cambios.Add(new CambioSesion("toleranciaMinutos", ToleranciaMinutos, tolerancia));
        }

        if (PorcentajeMinimo != porcentaje)
        {
            cambios.Add(new CambioSesion("porcentajeMinimo", PorcentajeMinimo, porcentaje));
        }

        if (ParametrosPersonalizados != parametrosPersonalizados)
        {
            cambios.Add(new CambioSesion("parametrosPersonalizados", ParametrosPersonalizados, parametrosPersonalizados));
        }

        Titulo = tituloValidado;
        InicioProgramadoUtc = inicioProgramadoUtc;
        FinProgramadoUtc = finProgramadoUtc;
        ToleranciaMinutos = tolerancia;
        PorcentajeMinimo = porcentaje;
        ParametrosPersonalizados = parametrosPersonalizados;

        return cambios;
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

    /// <summary>Cancela la sesión. El motivo, si lo hay, se guarda en la auditoría, no en la sesión.</summary>
    /// <exception cref="InvalidOperationException">Si la sesión no está en <see cref="EstadoSesion.Programada"/>.</exception>
    public void Cancelar()
    {
        if (Estado != EstadoSesion.Programada)
        {
            throw new InvalidOperationException("Solo se puede cancelar una sesión programada.");
        }

        Estado = EstadoSesion.Cancelada;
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

    private static void ValidarHorario(DateTime inicioProgramadoUtc, DateTime finProgramadoUtc)
    {
        if (finProgramadoUtc <= inicioProgramadoUtc)
        {
            throw new ArgumentException("El fin programado debe ser posterior al inicio programado.", nameof(finProgramadoUtc));
        }

        var duracion = finProgramadoUtc - inicioProgramadoUtc;
        if (duracion < TimeSpan.FromMinutes(DuracionMinimaMinutos) || duracion > TimeSpan.FromMinutes(DuracionMaximaMinutos))
        {
            throw new ArgumentException(
                $"La duración de la sesión debe estar entre {DuracionMinimaMinutos} y {DuracionMaximaMinutos} minutos.",
                nameof(finProgramadoUtc));
        }
    }

    private static int ValidarTolerancia(int toleranciaMinutos)
        => Guard.Rango(toleranciaMinutos, 0, 60, nameof(toleranciaMinutos));

    private static decimal ValidarPorcentaje(decimal porcentajeMinimo)
        => Guard.MaxDecimales(Guard.Rango(porcentajeMinimo, 0m, 100m, nameof(porcentajeMinimo)), 2, nameof(porcentajeMinimo));
}
