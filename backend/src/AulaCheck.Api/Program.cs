using AulaCheck.Api.OpenApi;
using AulaCheck.Api.Security;
using AulaCheck.Api.Validacion;
using AulaCheck.Application;
using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Integraciones;
using AulaCheck.Application.Reportes;
using AulaCheck.Application.Sesiones;
using AulaCheck.Application.Zoom;
using AulaCheck.Infrastructure;
using AulaCheck.Integrations;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Secretos locales (no versionados): appsettings.{Environment}.local.json, p. ej. Jwt:SigningKey en desarrollo.
// Se carga justo después de appsettings.{Environment}.json; las variables de entorno y la línea de comandos
// (si se usan, solo para el proceso) mantienen su precedencia.
AgregarConfiguracionLocal(builder);

// Capas de la solución.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddIntegrations(builder.Configuration);

// Sincronización con Canvas (simulado): umbral de protección contra retiros masivos, validado al arrancar.
builder.Services.AddOptions<SincronizacionCanvasOptions>()
    .Bind(builder.Configuration.GetSection(SincronizacionCanvasOptions.SectionName))
    .ValidateOnStart();

// Sesiones de clase (Fase 6): zona horaria académica y anticipación de inicio, validadas al arrancar.
builder.Services.AddOptions<SesionesOptions>()
    .Bind(builder.Configuration.GetSection(SesionesOptions.SectionName))
    .ValidateOnStart();

// Ingesta de eventos de reunión (Fase 7; hoy, de un simulador): margen de eventos tardíos, validado al arrancar.
builder.Services.AddOptions<ZoomOptions>()
    .Bind(builder.Configuration.GetSection(ZoomOptions.SectionName))
    .ValidateOnStart();

// Motor de asistencia (Fase 8): duración mínima de una sesión antes de exigir confirmación, validada al arrancar.
builder.Services.AddOptions<AsistenciaOptions>()
    .Bind(builder.Configuration.GetSection(AsistenciaOptions.SectionName))
    .ValidateOnStart();

// Reportes (Fase 9): umbral de riesgo, validado al arrancar.
builder.Services.AddOptions<ReportesOptions>()
    .Bind(builder.Configuration.GetSection(ReportesOptions.SectionName))
    .ValidateOnStart();

// Seguridad: JWT (HS256), autorización por roles y límite de intentos de inicio de sesión.
builder.Services.AddAulaCheckSecurity(builder.Configuration, builder.Environment);

// API.
// Errores 400 en español y sin mensajes internos de la deserialización JSON (D-B2).
builder.Services.AddControllers().AddMensajesEnEspanol();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
    options.AddOperationTransformer<BearerSecurityRequirementTransformer>();
});
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("La API responde"));

var app = builder.Build();

// Errores como application/problem+json (RFC 9457).
app.UseExceptionHandler();
app.UseStatusCodePages();

// Solo HTTP (http://localhost:5250): HTTPS no está habilitado, por eso no se usa UseHttpsRedirection.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // GET /openapi/v1.json
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "AulaCheck API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "AulaCheck API";
    });
}

// IP real del cliente detrás de Cloudflare Tunnel (opt-in por configuración); antes del limitador de intentos.
app.UseIpClienteCloudflare(app.Configuration);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

static void AgregarConfiguracionLocal(WebApplicationBuilder builder)
{
    var entorno = builder.Environment.EnvironmentName;
    var local = new JsonConfigurationSource
    {
        Path = $"appsettings.{entorno}.local.json",
        Optional = true,
        ReloadOnChange = false,
        FileProvider = builder.Environment.ContentRootFileProvider,
    };

    IConfigurationBuilder configuracion = builder.Configuration;
    var fuentes = configuracion.Sources;
    var indice = -1;
    for (var i = 0; i < fuentes.Count; i++)
    {
        if (fuentes[i] is JsonConfigurationSource json
            && string.Equals(json.Path, $"appsettings.{entorno}.json", StringComparison.OrdinalIgnoreCase))
        {
            indice = i;
        }
    }

    if (indice >= 0)
    {
        fuentes.Insert(indice + 1, local);
    }
    else
    {
        configuracion.Add(local);
    }
}

/// <summary>Punto de entrada de la API; parcial y público para las pruebas con WebApplicationFactory.</summary>
public partial class Program { }
