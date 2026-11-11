namespace AulaCheck.Integrations;

/// <summary>
/// Configuración de las fuentes de datos externas (sección <c>Integrations</c> de appsettings).
/// Hoy el único modo disponible es <see cref="SimulatedMode"/>: no existe integración real con Canvas ni con Zoom.
/// </summary>
public sealed class IntegrationOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Integrations";

    /// <summary>Modo simulado (el único disponible).</summary>
    public const string SimulatedMode = "Simulated";

    /// <summary>Modo de la fuente de datos de Canvas.</summary>
    public string CanvasMode { get; set; } = SimulatedMode;

    /// <summary>Modo de la fuente de eventos de Zoom.</summary>
    public string ZoomMode { get; set; } = SimulatedMode;
}
