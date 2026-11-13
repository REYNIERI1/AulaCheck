namespace AulaCheck.Domain.Enums;

/// <summary>
/// Conversión entre <see cref="AnomaliaEvento"/> y su código persistido/expuesto en MAYÚSCULAS_CON_GUION
/// (<c>INGRESO_REPETIDO</c>, <c>SALIDA_SIN_ENTRADA</c>, <c>AJUSTADO_AL_INICIO</c>, <c>AJUSTADO_AL_FIN</c>,
/// <c>EVENTO_TARDIO</c>, <c>EVENTO_FUTURO</c>, <c>FUERA_DE_HORARIO</c>, <c>ASISTENCIA_PROCESADA</c>).
/// Es la fuente única para el <c>ValueConverter</c> de EF Core, el CHECK de la columna y los DTO.
/// </summary>
public static class CodigosAnomaliaEvento
{
    private static readonly Dictionary<AnomaliaEvento, string> ACodigoMapa = new()
    {
        [AnomaliaEvento.IngresoRepetido] = "INGRESO_REPETIDO",
        [AnomaliaEvento.SalidaSinEntrada] = "SALIDA_SIN_ENTRADA",
        [AnomaliaEvento.AjustadoAlInicio] = "AJUSTADO_AL_INICIO",
        [AnomaliaEvento.AjustadoAlFin] = "AJUSTADO_AL_FIN",
        [AnomaliaEvento.EventoTardio] = "EVENTO_TARDIO",
        [AnomaliaEvento.EventoFuturo] = "EVENTO_FUTURO",
        [AnomaliaEvento.FueraDeHorario] = "FUERA_DE_HORARIO",
        [AnomaliaEvento.AsistenciaProcesada] = "ASISTENCIA_PROCESADA",
    };

    private static readonly Dictionary<string, AnomaliaEvento> DesdeCodigoMapa =
        ACodigoMapa.ToDictionary(par => par.Value, par => par.Key, StringComparer.Ordinal);

    /// <summary>Longitud máxima de un código (la columna es <c>nvarchar(40)</c>).</summary>
    public const int LongitudMaxima = 40;

    /// <summary>Todos los códigos válidos, en el orden de los valores del enum (para el CHECK de la columna).</summary>
    public static IReadOnlyList<string> Todos { get; } = ACodigoMapa.OrderBy(par => par.Key).Select(par => par.Value).ToArray();

    /// <summary>Devuelve el código de la anomalía (p. ej. <c>INGRESO_REPETIDO</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Si el valor no está definido.</exception>
    public static string ACodigo(AnomaliaEvento anomalia)
        => ACodigoMapa.TryGetValue(anomalia, out var codigo)
            ? codigo
            : throw new ArgumentOutOfRangeException(nameof(anomalia), anomalia, "Anomalía de evento no definida.");

    /// <summary>Convierte un código (sensible a mayúsculas) en la anomalía.</summary>
    /// <exception cref="ArgumentException">Si el código no es válido.</exception>
    public static AnomaliaEvento DesdeCodigo(string codigo)
        => TryDesdeCodigo(codigo, out var anomalia)
            ? anomalia
            : throw new ArgumentException("Código de anomalía de evento no válido.", nameof(codigo));

    /// <summary>Intenta convertir un código (sensible a mayúsculas) en la anomalía.</summary>
    public static bool TryDesdeCodigo(string? codigo, out AnomaliaEvento anomalia)
    {
        if (codigo is not null && DesdeCodigoMapa.TryGetValue(codigo, out anomalia))
        {
            return true;
        }

        anomalia = default;
        return false;
    }

    /// <summary>Indica si la anomalía es un motivo de rechazo (<c>EVENTO_TARDIO</c>, <c>EVENTO_FUTURO</c>,
    /// <c>FUERA_DE_HORARIO</c>, <c>ASISTENCIA_PROCESADA</c>).</summary>
    public static bool EsMotivoDeRechazo(AnomaliaEvento anomalia) => anomalia is
        AnomaliaEvento.EventoTardio or AnomaliaEvento.EventoFuturo or AnomaliaEvento.FueraDeHorario or AnomaliaEvento.AsistenciaProcesada;

    /// <summary>Indica si la anomalía es propia de un evento aceptado (<c>INGRESO_REPETIDO</c>,
    /// <c>SALIDA_SIN_ENTRADA</c>, <c>AJUSTADO_AL_INICIO</c>, <c>AJUSTADO_AL_FIN</c>).</summary>
    public static bool EsAnomaliaDeAceptado(AnomaliaEvento anomalia) => anomalia is
        AnomaliaEvento.IngresoRepetido or AnomaliaEvento.SalidaSinEntrada or AnomaliaEvento.AjustadoAlInicio or AnomaliaEvento.AjustadoAlFin;
}
