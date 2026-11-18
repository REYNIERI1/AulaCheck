using AulaCheck.Api.Contracts;
using AulaCheck.Application.Jitsi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Reuniones REALES con Jitsi as a Service. El docente de la asignatura (o el Administrador) crea la reunión; el
/// docente y los estudiantes matriculados obtienen su enlace de ingreso (JWT firmado en el servidor). El simulador de
/// Zoom sigue disponible en sus propios endpoints.
/// </summary>
[ApiController]
[Route("api/sesiones/{id:int}/reunion/jitsi")]
public sealed class JitsiController(JitsiService jitsi) : ControllerBase
{
    /// <summary>Crea la reunión real de la sesión (programada o en curso).</summary>
    /// <response code="201">Reunión creada.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión no existe o es de otro docente.</response>
    /// <response code="409"><c>REUNION_EXISTENTE</c> u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c> o <c>JITSI_NO_HABILITADO</c>.</response>
    [HttpPost]
    [Authorize(Roles = MapeoSesiones.RolesGestion)]
    [ProducesResponseType<ReunionResponse>(StatusCodes.Status201Created, "application/json")]
    public async Task<ActionResult<ReunionResponse>> Crear(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await jitsi.CrearReunionAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? CreatedAtRoute("ObtenerReunionSesion", new { id }, MapeoZoom.Mapear(resultado.Valor!))
            : this.Problema(resultado);
    }

    /// <summary>
    /// Enlace de ingreso: el docente de la asignatura (moderador) o un estudiante matriculado con la sesión En curso.
    /// </summary>
    /// <response code="200">Enlace (el JWT vence pronto).</response>
    /// <response code="403">El usuario es Administrador.</response>
    /// <response code="404">La sesión no existe, no tiene reunión Jitsi o el usuario no pertenece a ella.</response>
    /// <response code="422"><c>SESION_NO_ACTIVA</c> o <c>JITSI_NO_HABILITADO</c>.</response>
    [HttpPost("unirse")]
    [Authorize(Roles = "Docente,Estudiante")]
    [ProducesResponseType<EnlaceReunionResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<EnlaceReunionResponse>> Unirse(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await jitsi.UnirseAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? Ok(new EnlaceReunionResponse(resultado.Valor!.Url, resultado.Valor.Sala, resultado.Valor.Moderador, resultado.Valor.Proveedor))
            : this.Problema(resultado);
    }
}

/// <summary>Sesiones En curso del estudiante con reunión real, para que vea el botón «Unirme».</summary>
[ApiController]
[Route("api/estudiantes/me/sesiones-en-curso")]
[Authorize(Roles = "Estudiante")]
public sealed class SesionesEnCursoEstudianteController(JitsiService jitsi) : ControllerBase
{
    /// <summary>Lista las sesiones En curso con reunión real de las asignaturas del estudiante.</summary>
    /// <response code="200">Lista (puede estar vacía).</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SesionEnCursoResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<IReadOnlyList<SesionEnCursoResponse>>> Listar(CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await jitsi.ListarEnCursoDeEstudianteAsync(solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? Ok(resultado.Valor!.Select(s => new SesionEnCursoResponse(s.SesionId, s.AsignaturaId, s.CodigoAsignatura, s.NombreAsignatura, s.Titulo, s.InicioRealUtc)).ToList())
            : this.Problema(resultado);
    }
}

/// <summary>
/// Receptor de webhooks de JaaS (público por necesidad, pero AUTENTICADO): exige la firma HMAC <c>X-Jaas-Signature</c>
/// con marca de tiempo reciente y la cabecera <c>Authorization</c> configurada. Sin ambas, 401 sin detalles.
/// </summary>
[ApiController]
[Route("api/webhooks/jaas")]
[AllowAnonymous]
public sealed class WebhooksJaasController(
    JitsiService jitsi,
    Microsoft.Extensions.Options.IOptions<JitsiOptions> opciones,
    TimeProvider tiempo) : ControllerBase
{
    private const int MaxBytes = 256 * 1024;

    /// <summary>Recibe un evento de JaaS.</summary>
    /// <response code="200">Aceptado, duplicado o irrelevante.</response>
    /// <response code="401">Firma o autorización no válidas, o integración apagada.</response>
    /// <response code="413">Cuerpo demasiado grande.</response>
    /// <response code="503">Fallo transitorio: JaaS reintenta.</response>
    [HttpPost]
    [Validacion.LimiteCuerpo(MaxBytes)]
    public async Task<IActionResult> Recibir(CancellationToken cancellationToken)
    {
        var o = opciones.Value;
        if (!o.Habilitado)
        {
            return Unauthorized();
        }

        using var ms = new MemoryStream();
        await Request.Body.CopyToAsync(ms, cancellationToken);
        var cuerpo = ms.ToArray();

        if (!FirmaWebhookJaas.AutorizacionValida(Request.Headers.Authorization.ToString(), o.WebhookAuthorization)
            || !FirmaWebhookJaas.FirmaValida(Request.Headers["X-Jaas-Signature"].ToString(), cuerpo, o.WebhookSecret, tiempo.GetUtcNow(), o.ToleranciaFirmaSegundos))
        {
            return Unauthorized();
        }

        var resultado = await jitsi.ProcesarWebhookAsync(System.Text.Encoding.UTF8.GetString(cuerpo), cancellationToken);
        return resultado == ResultadoWebhook.Reintentar ? StatusCode(StatusCodes.Status503ServiceUnavailable) : Ok();
    }
}
