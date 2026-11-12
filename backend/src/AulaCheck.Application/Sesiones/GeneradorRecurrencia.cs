namespace AulaCheck.Application.Sesiones;

/// <summary>Intervalo semiabierto <c>[InicioUtc, FinUtc)</c> en UTC.</summary>
public sealed record IntervaloUtc(DateTime InicioUtc, DateTime FinUtc)
{
    /// <summary>Indica si se solapa con <c>[inicio, fin)</c> (intervalos semiabiertos).</summary>
    public bool SeSolapaCon(DateTime inicioUtc, DateTime finUtc) => InicioUtc < finUtc && inicioUtc < FinUtc;
}

/// <summary>Motivo por el que no se pudo generar una recurrencia.</summary>
public enum ErrorRecurrencia
{
    /// <summary>Sin error.</summary>
    Ninguno = 0,

    /// <summary>400: <c>fechaInicio</c> es posterior a <c>fechaFin</c>.</summary>
    RangoInvertido = 1,

    /// <summary>400: el rango cubre más días de los permitidos.</summary>
    RangoExcedido = 2,

    /// <summary>400: <c>diasSemana</c> vacío.</summary>
    SinDias = 3,

    /// <summary>400: la duración no está entre 15 y 480 minutos.</summary>
    DuracionInvalida = 4,

    /// <summary>400: ningún día del rango cae en <c>diasSemana</c>.</summary>
    SinSesiones = 5,

    /// <summary>422 <c>LIMITE_RECURRENCIA</c>: se generarían más sesiones de las permitidas.</summary>
    LimiteExcedido = 6,

    /// <summary>422 <c>HORA_LOCAL_INVALIDA</c>: la hora local no existe o es ambigua en una de las fechas.</summary>
    HoraLocalInvalida = 7,
}

/// <summary>Resultado de <see cref="GeneradorRecurrencia.Generar"/>.</summary>
/// <param name="Error">Motivo del rechazo, o <see cref="ErrorRecurrencia.Ninguno"/>.</param>
/// <param name="Sesiones">Intervalos generados, en orden cronológico (vacío si hay error).</param>
/// <param name="FechaInvalida">Fecha local afectada por <see cref="ErrorRecurrencia.HoraLocalInvalida"/>.</param>
public sealed record ResultadoRecurrencia(ErrorRecurrencia Error, IReadOnlyList<IntervaloUtc> Sesiones, DateOnly? FechaInvalida = null)
{
    /// <summary>Indica si se generaron las sesiones.</summary>
    public bool EsCorrecto => Error == ErrorRecurrencia.Ninguno;

    internal static ResultadoRecurrencia Fallo(ErrorRecurrencia error, DateOnly? fecha = null) => new(error, [], fecha);
}

/// <summary>
/// Generación pura (sin dependencias de infraestructura ni del reloj) de las sesiones de una recurrencia semanal:
/// una por cada fecha del rango cuyo día esté en la lista, a la hora local de la zona académica, convertida a UTC.
/// </summary>
public static class GeneradorRecurrencia
{
    /// <summary>Número máximo de días que puede cubrir el rango (ambos extremos incluidos).</summary>
    public const int MaxDiasRango = 183;

    /// <summary>Número máximo de sesiones de una recurrencia.</summary>
    public const int MaxSesiones = 100;

    /// <summary>Genera los intervalos UTC, o el motivo del rechazo.</summary>
    /// <param name="fechaInicio">Primera fecha local (incluida).</param>
    /// <param name="fechaFin">Última fecha local (incluida).</param>
    /// <param name="dias">Días de la semana (sin repetidos; los repetidos se ignoran).</param>
    /// <param name="horaInicio">Hora local de inicio.</param>
    /// <param name="duracionMinutos">Duración de cada sesión (15 a 480).</param>
    /// <param name="zona">Zona horaria académica.</param>
    public static ResultadoRecurrencia Generar(
        DateOnly fechaInicio,
        DateOnly fechaFin,
        IReadOnlyCollection<DayOfWeek> dias,
        TimeOnly horaInicio,
        int duracionMinutos,
        TimeZoneInfo zona)
    {
        ArgumentNullException.ThrowIfNull(dias);
        ArgumentNullException.ThrowIfNull(zona);

        if (fechaInicio > fechaFin)
        {
            return ResultadoRecurrencia.Fallo(ErrorRecurrencia.RangoInvertido);
        }

        if (fechaFin.DayNumber - fechaInicio.DayNumber + 1 > MaxDiasRango)
        {
            return ResultadoRecurrencia.Fallo(ErrorRecurrencia.RangoExcedido);
        }

        if (dias.Count == 0)
        {
            return ResultadoRecurrencia.Fallo(ErrorRecurrencia.SinDias);
        }

        if (duracionMinutos is < Domain.Entities.Academico.SesionClase.DuracionMinimaMinutos
            or > Domain.Entities.Academico.SesionClase.DuracionMaximaMinutos)
        {
            return ResultadoRecurrencia.Fallo(ErrorRecurrencia.DuracionInvalida);
        }

        var conjunto = dias.ToHashSet();
        var fechas = new List<DateOnly>();
        for (var fecha = fechaInicio; fecha <= fechaFin; fecha = fecha.AddDays(1))
        {
            if (!conjunto.Contains(fecha.DayOfWeek))
            {
                continue;
            }

            fechas.Add(fecha);
            if (fechas.Count > MaxSesiones)
            {
                return ResultadoRecurrencia.Fallo(ErrorRecurrencia.LimiteExcedido);
            }
        }

        if (fechas.Count == 0)
        {
            return ResultadoRecurrencia.Fallo(ErrorRecurrencia.SinSesiones);
        }

        var duracion = TimeSpan.FromMinutes(duracionMinutos);
        var sesiones = new List<IntervaloUtc>(fechas.Count);
        foreach (var fecha in fechas)
        {
            if (ALocalUtc(fecha, horaInicio, zona) is not { } inicioUtc)
            {
                return ResultadoRecurrencia.Fallo(ErrorRecurrencia.HoraLocalInvalida, fecha);
            }

            sesiones.Add(new IntervaloUtc(inicioUtc, inicioUtc + duracion));
        }

        return new ResultadoRecurrencia(ErrorRecurrencia.Ninguno, sesiones);
    }

    /// <summary>
    /// Convierte una fecha y hora locales de la zona a UTC. Devuelve <c>null</c> si la hora no existe (salto de
    /// horario de verano) o es ambigua (se repite al volver al horario estándar).
    /// </summary>
    public static DateTime? ALocalUtc(DateOnly fecha, TimeOnly hora, TimeZoneInfo zona)
    {
        ArgumentNullException.ThrowIfNull(zona);
        var local = fecha.ToDateTime(hora, DateTimeKind.Unspecified);
        if (zona.IsInvalidTime(local) || zona.IsAmbiguousTime(local))
        {
            return null;
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zona);
    }
}

/// <summary>Nombres en español (sin tilde, distinguiendo mayúsculas) de los días de la semana del contrato.</summary>
public static class DiasSemana
{
    /// <summary>Nombres válidos, de lunes a domingo.</summary>
    public static readonly IReadOnlyList<string> Nombres = ["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"];

    private static readonly DayOfWeek[] Valores =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    /// <summary>Convierte un nombre exacto (<c>Lunes</c>…<c>Domingo</c>); <c>null</c> si no es válido.</summary>
    public static DayOfWeek? Convertir(string? nombre)
    {
        for (var i = 0; i < Nombres.Count; i++)
        {
            if (string.Equals(Nombres[i], nombre, StringComparison.Ordinal))
            {
                return Valores[i];
            }
        }

        return null;
    }
}
