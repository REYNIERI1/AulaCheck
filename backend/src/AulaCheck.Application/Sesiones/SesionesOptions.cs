using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Sesiones;

/// <summary>Configuración de las sesiones de clase (sección <c>Sesiones</c>). El cliente no puede cambiarla.</summary>
public sealed class SesionesOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Sesiones";

    /// <summary>Zona horaria por defecto.</summary>
    public const string ZonaHorariaPorDefecto = "America/Tegucigalpa";

    /// <summary>Máximo admitido para <see cref="MinutosAnticipacionInicio"/> (un día).</summary>
    public const int MinutosAnticipacionMaximos = 1440;

    /// <summary>
    /// Zona horaria académica (identificador IANA, p. ej. <c>America/Tegucigalpa</c>, o de Windows). La recurrencia
    /// se expresa en la hora local de esta zona.
    /// </summary>
    public string ZonaHoraria { get; set; } = ZonaHorariaPorDefecto;

    /// <summary>Minutos antes del inicio programado desde los que se permite iniciar una sesión (0 a 1440).</summary>
    public int MinutosAnticipacionInicio { get; set; } = 60;

    /// <summary>
    /// Solo para ENTORNOS DE PRUEBA: permite crear y editar sesiones del mismo docente con horarios que se solapan
    /// (por defecto <c>false</c>: se rechaza con 409 <c>CONFLICTO_HORARIO</c>).
    /// </summary>
    public bool PermitirHorariosSolapados { get; set; }
}

/// <summary>Valida <see cref="SesionesOptions"/> al arrancar (la zona horaria debe existir en el sistema).</summary>
public sealed class SesionesOptionsValidator : IValidateOptions<SesionesOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SesionesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errores = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ZonaHoraria))
        {
            errores.Add("'Sesiones:ZonaHoraria' es obligatoria.");
        }
        else if (ZonaHorariaAcademica.Resolver(options.ZonaHoraria) is null)
        {
            errores.Add("'Sesiones:ZonaHoraria' no corresponde a ninguna zona horaria conocida por el sistema.");
        }

        if (options.MinutosAnticipacionInicio is < 0 or > SesionesOptions.MinutosAnticipacionMaximos)
        {
            errores.Add($"'Sesiones:MinutosAnticipacionInicio' debe estar entre 0 y {SesionesOptions.MinutosAnticipacionMaximos}.");
        }

        return errores.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errores);
    }
}

/// <summary>Resolución de la zona horaria académica.</summary>
public static class ZonaHorariaAcademica
{
    /// <summary>
    /// Busca la zona por su identificador. En .NET 10 sobre Windows (con ICU), <see cref="TimeZoneInfo.FindSystemTimeZoneById"/>
    /// admite identificadores IANA; si aun así no la encuentra, se intenta la conversión IANA → Windows.
    /// </summary>
    /// <returns>La zona, o <c>null</c> si no existe.</returns>
    public static TimeZoneInfo? Resolver(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var identificador = id.Trim();
        if (Buscar(identificador) is { } zona)
        {
            return zona;
        }

        return TimeZoneInfo.TryConvertIanaIdToWindowsId(identificador, out var windowsId) ? Buscar(windowsId) : null;
    }

    private static TimeZoneInfo? Buscar(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}
