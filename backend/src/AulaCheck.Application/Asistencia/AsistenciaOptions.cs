using AulaCheck.Domain.Entities.Academico;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Asistencia;

/// <summary>Configuración del proceso de asistencia (sección <c>Asistencia</c>). El cliente no puede cambiarla.</summary>
public sealed class AsistenciaOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Asistencia";

    /// <summary>
    /// Duración real mínima, en minutos (0 a 480, 5 por defecto). Una sesión más corta es una "sesión corta": solo la
    /// procesa el Administrador y con <c>confirmarSesionCorta: true</c>.
    /// </summary>
    public int DuracionMinimaMinutos { get; set; } = 5;
}

/// <summary>Valida <see cref="AsistenciaOptions"/> al arrancar.</summary>
public sealed class AsistenciaOptionsValidator : IValidateOptions<AsistenciaOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AsistenciaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.DuracionMinimaMinutos is < 0 or > SesionClase.DuracionMaximaMinutos
            ? ValidateOptionsResult.Fail($"'Asistencia:DuracionMinimaMinutos' debe estar entre 0 y {SesionClase.DuracionMaximaMinutos}.")
            : ValidateOptionsResult.Success;
    }
}
