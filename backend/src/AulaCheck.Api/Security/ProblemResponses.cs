using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Security;

/// <summary>
/// Escribe respuestas de error como <c>application/problem+json</c> fuera de MVC (eventos de JwtBearer y del
/// limitador de peticiones). Nunca incluye detalles de excepciones, tokens ni cabeceras.
/// </summary>
internal static class ProblemResponses
{
    /// <summary>Mensaje del 401 por falta de token o token inválido.</summary>
    public const string MensajeNoAutenticado = "Se requiere un token de acceso válido.";

    /// <summary>Mensaje del 403.</summary>
    public const string MensajeProhibido = "No tiene permisos para acceder a este recurso.";

    /// <summary>Mensaje del 401 de inicio de sesión (siempre el mismo).</summary>
    public const string MensajeCredencialesInvalidas = "Credenciales inválidas.";

    /// <summary>Mensaje del 429 (límite por cliente o cuenta bloqueada).</summary>
    public const string MensajeDemasiadosIntentos = "Demasiados intentos. Intente más tarde.";

    /// <summary>Escribe un ProblemDetails con el código y textos indicados.</summary>
    public static async Task WriteAsync(HttpContext httpContext, int statusCode, string title, string detail)
    {
        httpContext.Response.StatusCode = statusCode;
        var problem = new ProblemDetails { Status = statusCode, Title = title, Detail = detail };

        var service = httpContext.RequestServices.GetService<IProblemDetailsService>();
        if (service is not null && await service.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem }))
        {
            return;
        }

        // El cliente no aceptó JSON de forma explícita: se responde igualmente con problem+json.
        await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", httpContext.RequestAborted);
    }
}
