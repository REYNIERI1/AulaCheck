using System.Security.Claims;
using AulaCheck.Api.Security;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Traducción de los resultados de los casos de uso a respuestas HTTP (ProblemDetails con <c>detail</c> en español).</summary>
internal static class ResultadosHttp
{
    /// <summary>
    /// Respuesta de error de un resultado no correcto: 404, 409 o 422 como ProblemDetails (el <c>title</c> es el
    /// estándar del código), o 400 como ValidationProblemDetails con los errores por propiedad.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el resultado es correcto.</exception>
    public static ActionResult Problema<T>(this ControllerBase controller, Resultado<T> resultado)
    {
        switch (resultado.Tipo)
        {
            case TipoResultado.NoEncontrado:
                return ConExtensiones(controller.Problem(detail: resultado.Detalle, statusCode: StatusCodes.Status404NotFound), resultado);
            case TipoResultado.Conflicto:
                return ConExtensiones(controller.Problem(detail: resultado.Detalle, statusCode: StatusCodes.Status409Conflict), resultado);
            case TipoResultado.NoProcesable:
                return ConExtensiones(controller.Problem(detail: resultado.Detalle, statusCode: StatusCodes.Status422UnprocessableEntity), resultado);
            case TipoResultado.Validacion:
                foreach (var (propiedad, mensajes) in resultado.Errores)
                {
                    foreach (var mensaje in mensajes)
                    {
                        controller.ModelState.AddModelError(propiedad, mensaje);
                    }
                }

                return controller.ValidationProblem(controller.ModelState);
            default:
                throw new InvalidOperationException($"El resultado '{resultado.Tipo}' no es un error.");
        }
    }

    /// <summary>
    /// Agrega al ProblemDetails la extensión <c>codigo</c> (si el resultado la trae, p. ej. <c>CONFLICTO_HORARIO</c>) y
    /// las demás extensiones del resultado (p. ej. <c>estadoActual</c>). Los resultados de las fases anteriores no
    /// traen código y su respuesta no cambia.
    /// </summary>
    private static ObjectResult ConExtensiones<T>(ObjectResult respuesta, Resultado<T> resultado)
    {
        if (respuesta.Value is ProblemDetails problema)
        {
            if (resultado.Codigo is { } codigo)
            {
                problema.Extensions["codigo"] = codigo;
            }

            foreach (var (clave, valor) in resultado.Extensiones)
            {
                problema.Extensions[clave] = valor;
            }
        }

        return respuesta;
    }

    /// <summary>
    /// Solicitante a partir de los claims del token (<c>sub</c> y <c>role</c>), o <c>null</c> si falta el Id. Un rol
    /// distinto de Administrador o Docente se trata como Estudiante (sin acceso de lectura a la gestión académica).
    /// </summary>
    public static Solicitante? ObtenerSolicitante(this ClaimsPrincipal user)
    {
        if (user.ObtenerUsuarioId() is not { } usuarioId)
        {
            return null;
        }

        var rol = user.IsInRole(nameof(RolUsuario.Administrador)) ? RolUsuario.Administrador
            : user.IsInRole(nameof(RolUsuario.Docente)) ? RolUsuario.Docente
            : RolUsuario.Estudiante;
        return new Solicitante(usuarioId, rol);
    }
}
