using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Motor de asistencia y ajustes manuales de una sesión (Fase 8). Solo Administrador o el Docente de la asignatura
/// (un Estudiante recibe 403; una sesión de otro docente, 404). Las métricas salen de las participaciones, hoy
/// alimentadas por un SIMULADOR de Zoom: no existe ninguna conexión real con Zoom.
/// </summary>
/// <remarks>
/// Los errores 404, 409 y 422 son ProblemDetails con la extensión <c>codigo</c> cuando aplica. Orden de comprobación:
/// 401/403 → 400 → 404 → 409 (estado de la sesión) → 422 → 409 (concurrencia).
/// </remarks>
[ApiController]
[Route("api/sesiones/{id:int}/asistencia")]
[Authorize(Roles = MapeoSesiones.RolesGestion)]
public sealed class AsistenciaController(AsistenciaService asistencia) : ControllerBase
{
    /// <summary>
    /// Calcula la asistencia sin guardar nada. Admite sesiones <c>Finalizada</c> (dentro del margen de eventos tardíos,
    /// con la advertencia <c>MARGEN_EVENTOS_PENDIENTE</c>) y <c>Procesada</c> (lo que haría un recálculo, conservando
    /// los ajustes manuales).
    /// </summary>
    /// <response code="200">Resumen, filas (por número de cuenta) y advertencias.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="422"><c>SESION_NO_FINALIZADA</c>.</response>
    [HttpGet("vista-previa")]
    [ProducesResponseType<VistaPreviaAsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<VistaPreviaAsistenciaResponse>> VistaPrevia(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.VistaPreviaAsync(id, solicitante, cancellationToken);
        if (!resultado.EsCorrecto)
        {
            return this.Problema(resultado);
        }

        var v = resultado.Valor!;
        return Ok(new VistaPreviaAsistenciaResponse(MapeoAsistencia.Mapear(v.Resumen), v.Filas.Select(MapeoAsistencia.Mapear).ToList(), v.Advertencias));
    }

    /// <summary>
    /// Procesa la asistencia (<c>Finalizada → Procesada</c>). Exige que haya pasado el margen de eventos tardíos
    /// (<c>FinReal + Zoom:MargenEventosTardiosMinutos</c>). Una sesión corta (duración real menor que
    /// <c>Asistencia:DuracionMinimaMinutos</c>) solo la procesa el Administrador con <c>{ "confirmarSesionCorta": true }</c>.
    /// El cuerpo es opcional.
    /// </summary>
    /// <response code="200">Resumen y filas guardadas.</response>
    /// <response code="400">Cuerpo no válido.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>TRANSICION_NO_PERMITIDA</c> (con <c>estadoActual</c>; incluye repetir el proceso) u <c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>MARGEN_EVENTOS_PENDIENTE</c> (con <c>disponibleDesdeUtc</c>), <c>SESION_CORTA_REQUIERE_ADMINISTRADOR</c> o <c>SESION_CORTA_REQUIERE_CONFIRMACION</c>.</response>
    [HttpPost("procesar")]
    [ProducesResponseType<AsistenciaSesionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<AsistenciaSesionResponse>> Procesar(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProcesarAsistenciaRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.ProcesarAsync(id, request?.ConfirmarSesionCorta ?? false, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoAsistencia.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Recalcula la asistencia de una sesión <c>Procesada</c> con las participaciones vigentes: inserta las filas
    /// nuevas, actualiza las automáticas que cambian, conserva el estado de las manuales (solo actualiza sus métricas) y
    /// no toca las de estudiantes que ya no están en el universo. Es idempotente. Sin cuerpo.
    /// </summary>
    /// <response code="200">Resultado del recálculo.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_PROCESADA</c>.</response>
    [HttpPost("recalcular")]
    [ProducesResponseType<RecalculoAsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<RecalculoAsistenciaResponse>> Recalcular(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.RecalcularAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoAsistencia.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Lista la asistencia guardada de una sesión procesada, por número de cuenta.</summary>
    /// <response code="200">Filas de asistencia.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="422"><c>SESION_NO_PROCESADA</c>.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AsistenciaResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AsistenciaResponse>>> Listar(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.ListarAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(resultado.Valor!.Select(MapeoAsistencia.Mapear).ToList()) : this.Problema(resultado);
    }

    /// <summary>Resumen de la asistencia de una sesión procesada.</summary>
    /// <response code="200">Resumen.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de una asignatura de otro docente.</response>
    /// <response code="422"><c>SESION_NO_PROCESADA</c>.</response>
    [HttpGet("resumen")]
    [ProducesResponseType<ResumenAsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<ResumenAsistenciaResponse>> Resumen(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.ResumenAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoAsistencia.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>
    /// Ajusta manualmente el estado de la asistencia de un estudiante en una sesión procesada. Cuerpo:
    /// <c>{ "estado": "Presente"|"Tarde"|"Ausente"|"Justificado", "motivo": "…" }</c> (motivo de 1 a 500 caracteres).
    /// Queda registrado en el historial de ajustes; se permiten ajustes sucesivos.
    /// </summary>
    /// <response code="200">La fila ajustada.</response>
    /// <response code="400">Estado o motivo no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión no existe o es de otro docente, o el estudiante no tiene asistencia en ella.</response>
    /// <response code="409"><c>OPERACION_CONCURRENTE</c>.</response>
    /// <response code="422"><c>SESION_NO_PROCESADA</c> o <c>ESTADO_SIN_CAMBIO</c>.</response>
    [HttpPatch("{estudianteId:int}")]
    [ProducesResponseType<AsistenciaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<AsistenciaResponse>> Ajustar(
        int id,
        int estudianteId,
        [FromBody] AjustarAsistenciaRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.AjustarAsync(
            id,
            estudianteId,
            Enum.Parse<EstadoAsistencia>(request.Estado!, ignoreCase: false),
            request.Motivo,
            solicitante,
            cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoAsistencia.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>Historial de ajustes manuales de la asistencia de un estudiante en la sesión, en orden cronológico.</summary>
    /// <response code="200">Ajustes (puede estar vacío).</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">La sesión no existe o es de otro docente, o el estudiante no tiene asistencia en ella.</response>
    [HttpGet("{estudianteId:int}/ajustes")]
    [ProducesResponseType<IReadOnlyList<AjusteAsistenciaResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AjusteAsistenciaResponse>>> Ajustes(int id, int estudianteId, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.ListarAjustesAsync(id, estudianteId, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(resultado.Valor!.Select(MapeoAsistencia.Mapear).ToList()) : this.Problema(resultado);
    }
}

/// <summary>Asistencias del estudiante autenticado (Fase 8). Solo rol Estudiante; los demás roles reciben 403.</summary>
[ApiController]
[Route("api/estudiantes/me/asistencias")]
[Authorize(Roles = nameof(RolUsuario.Estudiante))]
public sealed class MisAsistenciasController(AsistenciaService asistencia) : ControllerBase
{
    /// <summary>
    /// Lista las asistencias propias en sesiones procesadas (paginado), de la más reciente a la más antigua (inicio real).
    /// No incluye el motivo de los ajustes.
    /// </summary>
    /// <param name="pagina">Página, desde 1.</param>
    /// <param name="tamano">Tamaño de página, de 1 a 100 (por defecto 20).</param>
    /// <param name="asignaturaId">Solo las de esta asignatura.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Página de asistencias (vacía si el usuario no tiene ficha de estudiante).</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Estudiante.</response>
    [HttpGet]
    [ProducesResponseType<PaginaResponse<MiAsistenciaResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PaginaResponse<MiAsistenciaResponse>>> Listar(
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La página debe ser mayor o igual que 1.")] int pagina = 1,
        [FromQuery, Range(1, Paginacion.TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")] int tamano = Paginacion.TamanoPorDefecto,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La asignatura debe ser un identificador mayor que cero.")] int? asignaturaId = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await asistencia.ListarMiasAsync(pagina, tamano, asignaturaId, solicitante, cancellationToken);
        return Ok(new PaginaResponse<MiAsistenciaResponse>(
            resultado.Items.Select(MapeoAsistencia.Mapear).ToList(),
            resultado.Total,
            resultado.NumeroPagina,
            resultado.Tamano));
    }
}

/// <summary>Conversión de los resultados de la Fase 8 a los contratos de la API.</summary>
internal static class MapeoAsistencia
{
    public static AsistenciaResponse Mapear(FilaAsistencia f)
        => new(
            f.EstudianteId,
            f.NumeroCuenta,
            f.NombreCompleto,
            f.Estado.ToString(),
            f.PrimeraEntradaUtc,
            f.UltimaSalidaUtc,
            D2(f.MinutosConectado),
            D2(f.PorcentajeConexion),
            f.NumeroReconexiones,
            f.EsAjusteManual,
            f.CalculadoEnUtc,
            Mapear(f.Explicacion));

    public static ResumenAsistenciaResponse Mapear(ResumenAsistencia r)
        => new(
            r.SesionId,
            r.EstadoSesion.ToString(),
            D2(r.DuracionRealMinutos),
            r.ToleranciaMinutos,
            D2(r.PorcentajeMinimo),
            r.Total,
            r.Presentes,
            r.Tardes,
            r.Ausentes,
            r.Justificados,
            D2(r.PorcentajeAsistencia),
            D2(r.PorcentajeAsistenciaConJustificados));

    public static AsistenciaSesionResponse Mapear(AsistenciaSesion a)
        => new(Mapear(a.Resumen), a.Filas.Select(Mapear).ToList());

    public static RecalculoAsistenciaResponse Mapear(ResultadoRecalculo r)
        => new(
            new TotalesAsistenciaResponse(r.Totales.Total, r.Totales.Presentes, r.Totales.Tardes, r.Totales.Ausentes, r.Totales.Justificados),
            r.Nuevas,
            r.Actualizadas,
            r.SinCambios,
            r.ManualesConservadas,
            r.CambiosDeEstado.Select(c => new CambioEstadoAsistenciaResponse(c.EstudianteId, c.Anterior.ToString(), c.Nuevo.ToString())).ToList());

    public static AjusteAsistenciaResponse Mapear(AjusteAsistenciaLectura a)
        => new(
            a.Id,
            a.EstadoAnterior.ToString(),
            a.EstadoNuevo.ToString(),
            a.Motivo,
            new UsuarioAuditoriaResponse(a.Usuario.Id, a.Usuario.NombreCompleto, a.Usuario.Rol),
            a.FechaUtc);

    public static MiAsistenciaResponse Mapear(MiAsistencia m)
        => new(
            m.SesionId,
            new AsignaturaMiAsistenciaResponse(m.AsignaturaId, m.AsignaturaCodigo, m.AsignaturaNombre),
            m.Titulo,
            m.InicioRealUtc,
            m.Estado.ToString(),
            D2(m.PorcentajeConexion),
            D2(m.MinutosConectado),
            m.EsAjusteManual,
            Mapear(m.Explicacion));

    private static ExplicacionResponse Mapear(Explicacion e) => new(e.Codigo, e.Texto);

    /// <summary>
    /// O8-1: misma escala en todas las respuestas, se calculen en memoria o se lean de la base (<c>decimal(…,2)</c>):
    /// redondea a 2 decimales y fija la escala en 2 (<c>100</c> → <c>100.00</c>). Sumar <c>0.00m</c> conserva el
    /// valor y lleva la escala al máximo de ambos operandos.
    /// </summary>
    internal static decimal D2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero) + 0.00m;
}
