using AulaCheck.Application.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace AulaCheck.Api.Security;

/// <summary>
/// Validación de sesión contra la base de datos, ejecutada en <see cref="JwtBearerEvents.OnTokenValidated"/> después de
/// verificar firma, emisor, audiencia y vigencia. Si la sesión no es válida, la autenticación falla y el endpoint
/// protegido responde con el 401 de siempre (evento <c>OnChallenge</c>). Nunca registra el token: solo el
/// Id del usuario y el motivo.
/// </summary>
internal static partial class ValidacionSesion
{
    /// <summary>Mensaje interno de <c>context.Fail</c> (no llega al cliente).</summary>
    public const string MensajeFallo = "La sesión del token no es válida.";

    private const string CategoriaLog = "AulaCheck.Api.Security.ValidacionSesion";

    /// <summary>Manejador de <see cref="JwtBearerEvents.OnTokenValidated"/>.</summary>
    public static async Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        var httpContext = context.HttpContext;

        // Los endpoints anónimos (login, /health, OpenAPI) no usan la identidad: no se consulta la base para ellos,
        // así /health sigue sin depender de la base aunque el cliente envíe su token. Los endpoints protegidos
        // (incluidos los de la política de reserva, sin [AllowAnonymous]) se validan siempre.
        //
        // Tampoco se consulta para las peticiones que ningún endpoint protegido va a atender (observación O-1):
        // - sin endpoint (ruta inexistente): responden 404 sin tocar la base, aunque traigan un token;
        // - endpoints de rechazo del enrutamiento (405 método no permitido, 415 tipo de contenido no soportado), que no
        //   son acciones de controlador ni declaran [Authorize]. Es el mismo criterio que la política de reserva.
        if (!RequiereValidacion(httpContext.GetEndpoint()))
        {
            return;
        }

        var principal = context.Principal;
        var usuarioId = principal?.ObtenerUsuarioId();
        ResultadoValidacionSesion resultado;
        if (principal is null || usuarioId is null)
        {
            resultado = ResultadoValidacionSesion.UsuarioInexistente;
        }
        else
        {
            var sesiones = httpContext.RequestServices.GetRequiredService<SesionService>();
            resultado = await sesiones.ValidarAsync(
                usuarioId.Value,
                principal.ObtenerSelloSeguridad(),
                principal.ObtenerJti(),
                httpContext.RequestAborted);
        }

        if (resultado == ResultadoValidacionSesion.Valida)
        {
            return;
        }

        var logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(CategoriaLog);
        LogSesionRechazada(logger, usuarioId, resultado);
        context.Fail(MensajeFallo);
    }

    /// <summary>
    /// Indica si la petición necesita validar la sesión contra la base: solo si hay un endpoint, no es anónimo y es
    /// una acción de controlador o declara autorización explícita (<see cref="IAuthorizeData"/>).
    /// </summary>
    private static bool RequiereValidacion(Endpoint? endpoint)
    {
        if (endpoint is null)
        {
            return false;
        }

        var metadata = endpoint.Metadata;
        if (metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return false;
        }

        return metadata.GetMetadata<ControllerActionDescriptor>() is not null
            || metadata.GetMetadata<IAuthorizeData>() is not null;
    }

    [LoggerMessage(EventId = 1201, Level = LogLevel.Information, Message = "Token rechazado por la validación de sesión. UsuarioId={UsuarioId}, Motivo={Motivo}")]
    private static partial void LogSesionRechazada(ILogger logger, int? usuarioId, ResultadoValidacionSesion motivo);
}
