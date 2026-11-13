using Microsoft.Extensions.Options;

namespace AulaCheck.Integrations.Zoom;

/// <summary>
/// Configuración del SIMULADOR de Zoom (sección <c>Integrations:Zoom</c>). No existe ninguna conexión real con Zoom:
/// los escenarios son archivos JSON ficticios.
/// </summary>
public sealed class ZoomSimulatorOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Integrations:Zoom";

    /// <summary>Ruta por defecto, relativa a la raíz del repositorio.</summary>
    public const string RutaDatosPorDefecto = "simulators/data/zoom";

    /// <summary>Longitud máxima admitida para <see cref="RutaDatos"/>.</summary>
    public const int LongitudMaximaRuta = 260;

    /// <summary>
    /// Carpeta raíz de los datos simulados. Los escenarios están en <c>&lt;RutaDatos&gt;/escenarios/&lt;nombre&gt;.json</c>.
    /// Absoluta, o relativa a la raíz del contenido (ContentRootPath) o a alguna carpeta superior dentro del repositorio
    /// (misma resolución que el simulador de Canvas).
    /// </summary>
    public string RutaDatos { get; set; } = RutaDatosPorDefecto;
}

/// <summary>
/// Validación de <see cref="ZoomSimulatorOptions"/>: la ruta no puede estar vacía, ser demasiado larga ni contener
/// caracteres no válidos. Que la carpeta exista NO se valida aquí (no bloquea el arranque): lo informa
/// <see cref="ZoomSimulatorStartupCheck"/> y, si falta, solo falla la operación del simulador.
/// </summary>
internal sealed class ZoomSimulatorOptionsValidator : IValidateOptions<ZoomSimulatorOptions>
{
    public ValidateOptionsResult Validate(string? name, ZoomSimulatorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var ruta = options.RutaDatos;
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return ValidateOptionsResult.Fail("'Integrations:Zoom:RutaDatos' no puede estar vacía.");
        }

        if (ruta.Length > ZoomSimulatorOptions.LongitudMaximaRuta)
        {
            return ValidateOptionsResult.Fail(
                $"'Integrations:Zoom:RutaDatos' supera {ZoomSimulatorOptions.LongitudMaximaRuta} caracteres.");
        }

        if (ruta.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return ValidateOptionsResult.Fail("'Integrations:Zoom:RutaDatos' contiene caracteres no válidos.");
        }

        return ValidateOptionsResult.Success;
    }
}
