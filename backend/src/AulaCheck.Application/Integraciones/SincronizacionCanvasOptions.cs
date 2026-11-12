using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Integraciones;

/// <summary>
/// Protección contra retiros masivos de la sincronización con Canvas (sección <c>Integrations:Canvas</c>). Otras
/// claves de esa sección (p. ej. la ruta de los datos del simulador) pertenecen al proyecto Integrations.
/// </summary>
public sealed class SincronizacionCanvasOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Integrations:Canvas";

    /// <summary>
    /// Porcentaje de las matrículas administradas activas de un curso que, si se supera (y también
    /// <see cref="UmbralRetiroMinimo"/>), cancela los retiros de ese curso.
    /// </summary>
    public int UmbralRetiroPorcentaje { get; set; } = 50;

    /// <summary>Número de retiros de un curso que hay que superar para que se aplique el umbral porcentual.</summary>
    public int UmbralRetiroMinimo { get; set; } = 2;
}

/// <summary>Valida <see cref="SincronizacionCanvasOptions"/> al arrancar.</summary>
public sealed class SincronizacionCanvasOptionsValidator : IValidateOptions<SincronizacionCanvasOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SincronizacionCanvasOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errores = new List<string>();

        if (options.UmbralRetiroPorcentaje is < 0 or > 100)
        {
            errores.Add("'Integrations:Canvas:UmbralRetiroPorcentaje' debe estar entre 0 y 100.");
        }

        if (options.UmbralRetiroMinimo < 0)
        {
            errores.Add("'Integrations:Canvas:UmbralRetiroMinimo' no puede ser negativo.");
        }

        return errores.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errores);
    }
}

/// <summary>Umbral de retiros por curso.</summary>
/// <param name="Porcentaje">Porcentaje de las matrículas administradas activas (0 a 100).</param>
/// <param name="Minimo">Número de retiros que hay que superar.</param>
public sealed record UmbralRetiro(int Porcentaje, int Minimo)
{
    /// <summary>
    /// Indica si los retiros de un curso se bloquean: superan el porcentaje de las administradas activas y además
    /// son más que el mínimo.
    /// </summary>
    public bool Bloquea(int retiros, int administradasActivas)
        => retiros > Minimo && (long)retiros * 100 > (long)administradasActivas * Porcentaje;
}
