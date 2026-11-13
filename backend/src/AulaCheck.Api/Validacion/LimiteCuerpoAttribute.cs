using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace AulaCheck.Api.Validacion;

/// <summary>
/// Limita el tamaño del cuerpo de una acción y responde <b>413</b> como ProblemDetails (en español). Es un filtro de
/// recurso: se ejecuta después de la autenticación y la autorización (401/403) y antes del enlace del modelo (400),
/// así que respeta el orden 401/403 → 413 → 400.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Con <c>Content-Length</c> mayor que el límite, responde 413 sin leer el cuerpo.</item>
/// <item>Sin <c>Content-Length</c> (cuerpo por fragmentos), fija el límite del servidor
/// (<see cref="IHttpMaxRequestBodySizeFeature"/>); si se supera durante la lectura, traduce el
/// <see cref="BadHttpRequestException"/> a la misma respuesta 413.</item>
/// </list>
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class LimiteCuerpoAttribute(long maximoBytes) : Attribute, IAsyncResourceFilter
{
    /// <summary>Tamaño máximo del cuerpo en bytes.</summary>
    public long MaximoBytes { get; } = maximoBytes;

    /// <inheritdoc />
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var http = context.HttpContext;
        if (http.Request.ContentLength is { } longitud && longitud > MaximoBytes)
        {
            context.Result = Respuesta(http);
            return;
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
        {
            limite.MaxRequestBodySize = MaximoBytes;
        }

        var ejecutado = await next();
        if (ejecutado.Exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } && !ejecutado.ExceptionHandled)
        {
            // Se escribe aquí (sin asignar Result) para que la respuesta se ejecute una sola vez.
            ejecutado.ExceptionHandled = true;
            if (!http.Response.HasStarted)
            {
                await Respuesta(http).ExecuteResultAsync(new ActionContext(http, context.RouteData, context.ActionDescriptor));
            }
        }
    }

    private ObjectResult Respuesta(HttpContext http)
    {
        var fabrica = http.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problema = fabrica.CreateProblemDetails(
            http,
            StatusCodes.Status413PayloadTooLarge,
            detail: $"El cuerpo de la petición no puede superar {MaximoBytes / 1024} KB.");
        var resultado = new ObjectResult(problema) { StatusCode = StatusCodes.Status413PayloadTooLarge };
        resultado.ContentTypes.Add("application/problem+json");
        return resultado;
    }
}
