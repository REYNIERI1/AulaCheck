namespace AulaCheck.Api.Contracts;

/// <summary>Respuesta de <c>GET /health</c> (ver docs/contrato-api.md).</summary>
/// <param name="Status">Estado global: <c>Healthy</c>, <c>Degraded</c> o <c>Unhealthy</c>.</param>
/// <param name="Service">Nombre del servicio (<c>AulaCheck.Api</c>).</param>
/// <param name="Version">Versión del ensamblado de la API, sin metadatos de compilación.</param>
/// <param name="Environment">Entorno de ejecución (p. ej. <c>Development</c>).</param>
/// <param name="TimestampUtc">Fecha y hora UTC en que se generó la respuesta.</param>
/// <param name="Integrations">Modo de las fuentes de datos externas (hoy, simuladores).</param>
/// <param name="Checks">Resultado de cada chequeo de salud.</param>
public sealed record HealthResponse(
    string Status,
    string Service,
    string Version,
    string Environment,
    DateTime TimestampUtc,
    HealthIntegrations Integrations,
    IReadOnlyList<HealthCheckEntry> Checks);

/// <summary>Modo de cada fuente de datos externa.</summary>
/// <param name="Canvas">Fuente de cursos y estudiantes (simulador de Canvas).</param>
/// <param name="Zoom">Fuente de eventos de reunión (simulador de Zoom).</param>
public sealed record HealthIntegrations(IntegrationStatus Canvas, IntegrationStatus Zoom);

/// <summary>Modo y descripción de una fuente de datos externa.</summary>
/// <param name="Mode">Modo configurado; hoy siempre <c>Simulated</c>.</param>
/// <param name="Description">Descripción legible del modo.</param>
public sealed record IntegrationStatus(string Mode, string Description);

/// <summary>Resultado de un chequeo de salud individual.</summary>
/// <param name="Name">Nombre del chequeo.</param>
/// <param name="Status">Estado del chequeo: <c>Healthy</c>, <c>Degraded</c> o <c>Unhealthy</c>.</param>
/// <param name="Description">Descripción del resultado, si existe.</param>
public sealed record HealthCheckEntry(string Name, string Status, string? Description);
