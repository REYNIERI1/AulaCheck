using AulaCheck.Application;
using AulaCheck.Infrastructure;
using AulaCheck.Integrations;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Capas de la solución.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddIntegrations(builder.Configuration);

// API.
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("La API responde"));

var app = builder.Build();

// Errores como application/problem+json (RFC 9457).
app.UseExceptionHandler();
app.UseStatusCodePages();

// Solo HTTP (http://localhost:5250): HTTPS no está habilitado, por eso no se usa UseHttpsRedirection.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // GET /openapi/v1.json
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "AulaCheck API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "AulaCheck API";
    });
}

app.UseAuthorization();

app.MapControllers();

app.Run();

/// <summary>Punto de entrada de la API; parcial y público para las pruebas con WebApplicationFactory.</summary>
public partial class Program { }
