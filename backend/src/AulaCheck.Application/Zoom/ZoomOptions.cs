using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Zoom;

/// <summary>Configuración de la ingesta de eventos de reunión (sección <c>Zoom</c>). El cliente no puede cambiarla.</summary>
public sealed class ZoomOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Zoom";

    /// <summary>Máximo admitido para <see cref="MargenEventosTardiosMinutos"/> (un día).</summary>
    public const int MargenMaximoMinutos = 1440;

    /// <summary>
    /// Minutos después de <c>FinRealUtc</c> en los que todavía se admiten eventos de una sesión finalizada (0 a 1440,
    /// 15 por defecto). Después, cada evento se guarda como <c>Rechazado</c> con <c>EVENTO_TARDIO</c>.
    /// </summary>
    public int MargenEventosTardiosMinutos { get; set; } = 15;
}

/// <summary>Valida <see cref="ZoomOptions"/> al arrancar.</summary>
public sealed class ZoomOptionsValidator : IValidateOptions<ZoomOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ZoomOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.MargenEventosTardiosMinutos is < 0 or > ZoomOptions.MargenMaximoMinutos
            ? ValidateOptionsResult.Fail($"'Zoom:MargenEventosTardiosMinutos' debe estar entre 0 y {ZoomOptions.MargenMaximoMinutos}.")
            : ValidateOptionsResult.Success;
    }
}
