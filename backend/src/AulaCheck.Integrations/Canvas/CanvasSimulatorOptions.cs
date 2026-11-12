namespace AulaCheck.Integrations.Canvas;

/// <summary>
/// Configuración del SIMULADOR de Canvas (sección <c>Integrations:Canvas</c>). No existe integración real con Canvas:
/// los datos son archivos JSON ficticios. Los umbrales de retiro de la misma sección los enlaza la API en
/// <c>SincronizacionCanvasOptions</c> (Application).
/// </summary>
public sealed class CanvasSimulatorOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Integrations:Canvas";

    /// <summary>Ruta por defecto, relativa a la raíz del repositorio.</summary>
    public const string RutaDatosPorDefecto = "simulators/data/canvas";

    /// <summary>
    /// Carpeta raíz de los datos simulados. Dentro hay una subcarpeta por periodo (<c>2026-III/</c>).
    /// Absoluta, o relativa a la raíz del contenido (ContentRootPath) o a alguna carpeta superior dentro del repositorio.
    /// Para un escenario de QA: <c>simulators/data/canvas/escenarios/&lt;nombre&gt;</c>.
    /// </summary>
    public string RutaDatos { get; set; } = RutaDatosPorDefecto;
}
