using System.Reflection;
using AulaCheck.Api.Contracts;
using AulaCheck.Integrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AulaCheck.Api.Controllers;

/// <summary>Estado del servicio. Anónimo y sin dependencia de la base de datos.</summary>
[ApiController]
[Route("health")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class HealthController(
    HealthCheckService healthCheckService,
    IOptions<IntegrationOptions> integrationOptions,
    IHostEnvironment environment) : ControllerBase
{
    private const string ServiceName = "AulaCheck.Api";

    private static readonly string ApiVersion = ResolveVersion(typeof(HealthController).Assembly);

    /// <summary>Devuelve el estado de la API, el modo de las integraciones y el resultado de cada chequeo.</summary>
    /// <response code="200">Todos los chequeos están sanos.</response>
    /// <response code="503">Algún chequeo falló.</response>
    [HttpGet]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(cancellationToken);
        var options = integrationOptions.Value;

        var response = new HealthResponse(
            Status: report.Status.ToString(),
            Service: ServiceName,
            Version: ApiVersion,
            Environment: environment.EnvironmentName,
            TimestampUtc: DateTime.UtcNow,
            Integrations: new HealthIntegrations(
                Canvas: new IntegrationStatus(options.CanvasMode, "Simulador de Canvas (no hay integración real)"),
                Zoom: new IntegrationStatus(options.ZoomMode, "Simulador de Zoom (no hay integración real)")),
            Checks: report.Entries
                .Select(entry => new HealthCheckEntry(entry.Key, entry.Value.Status.ToString(), entry.Value.Description))
                .ToList());

        return report.Status == HealthStatus.Healthy
            ? Ok(response)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }

    /// <summary>Obtiene la versión informativa del ensamblado sin el sufijo <c>+hash</c> de SourceLink.</summary>
    private static string ResolveVersion(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plus = informational.IndexOf('+', StringComparison.Ordinal);
            return plus >= 0 ? informational[..plus] : informational;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
