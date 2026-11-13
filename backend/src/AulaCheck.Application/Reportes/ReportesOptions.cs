using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Reportes;

/// <summary>Configuración de los reportes (sección <c>Reportes</c>). El cliente no puede cambiarla.</summary>
public sealed class ReportesOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Reportes";

    /// <summary>
    /// Umbral de riesgo (0 a 100, 80 por defecto): un estudiante con sesiones y <c>porcentajeAsistencia</c> menor que
    /// este valor queda marcado <c>enRiesgo</c> (indicador informativo).
    /// </summary>
    public decimal UmbralRiesgoPorcentaje { get; set; } = 80m;
}

/// <summary>Valida <see cref="ReportesOptions"/> al arrancar.</summary>
public sealed class ReportesOptionsValidator : IValidateOptions<ReportesOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ReportesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.UmbralRiesgoPorcentaje is < 0m or > 100m
            ? ValidateOptionsResult.Fail("'Reportes:UmbralRiesgoPorcentaje' debe estar entre 0 y 100.")
            : ValidateOptionsResult.Success;
    }
}

/// <summary>Códigos y límites de la Fase 9.</summary>
public static class CodigosReportes
{
    /// <summary>422: la exportación supera <see cref="EscritorCsv.MaxFilas"/> filas.</summary>
    public const string LimiteExportacion = "LIMITE_EXPORTACION";

    /// <summary>Rango máximo de <c>?desde=&amp;hasta=</c>, en días.</summary>
    public const int RangoMaximoDias = 366;
}
