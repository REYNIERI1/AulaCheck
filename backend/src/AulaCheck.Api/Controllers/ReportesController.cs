using System.ComponentModel.DataAnnotations;
using AulaCheck.Api.Contracts;
using AulaCheck.Api.Validacion;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Reportes;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>
/// Reportes, historial y exportación CSV (Fase 9). Solo lectura, a partir de la asistencia de sesiones
/// <c>Procesada</c> (las métricas vienen de participaciones simuladas). Administrador o el Docente de la asignatura;
/// un Estudiante recibe 403 y una asignatura o sesión de otro docente, 404.
/// </summary>
/// <remarks>
/// Filtros <c>?desde=&amp;hasta=</c>: instantes con zona sobre <c>InicioRealUtc</c> (<c>desde ≤ inicio &lt; hasta</c>),
/// <c>desde ≤ hasta</c> y como máximo 366 días (400). Los CSV (RFC 4180, UTF-8 con BOM, CRLF) no incluyen correos ni
/// motivos de ajustes; más de 10 000 filas → 422 <c>LIMITE_EXPORTACION</c>.
/// </remarks>
[ApiController]
[Route("api")]
[Authorize(Roles = MapeoSesiones.RolesGestion)]
public sealed class ReportesController(ReportesService reportes) : ControllerBase
{
    /// <summary>Reporte de asistencia de una asignatura: sesiones, indicadores por estudiante y totales.</summary>
    /// <param name="id">Asignatura.</param>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">El reporte.</response>
    /// <response code="400">Fechas sin zona, <c>desde &gt; hasta</c> o rango mayor de 366 días.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de otro docente.</response>
    [HttpGet("asignaturas/{id:int}/reportes/asistencia")]
    [ProducesResponseType<ReporteAsignaturaResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<ReporteAsignaturaResponse>> ReporteAsignatura(
        int id,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.ReporteAsignaturaAsync(id, Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoReportes.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>CSV del reporte de una asignatura (una fila por estudiante).</summary>
    /// <param name="id">Asignatura.</param>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">CSV <c>asistencia-asignatura-{id}.csv</c>.</response>
    /// <response code="400">Fechas sin zona, <c>desde &gt; hasta</c> o rango mayor de 366 días.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de otro docente.</response>
    /// <response code="422"><c>LIMITE_EXPORTACION</c>.</response>
    [HttpGet("asignaturas/{id:int}/reportes/asistencia.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult> ReporteAsignaturaCsv(
        int id,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.ReporteAsignaturaCsvAsync(id, Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Csv(resultado.Valor!) : this.Problema(resultado);
    }

    /// <summary>
    /// CSV de detalle de una asignatura: una fila por estudiante y por sesión procesada, con la fecha y la hora de la clase.
    /// Complementa al resumen por estudiante (<c>asistencia.csv</c>), que no cambia.
    /// </summary>
    /// <param name="id">Asignatura.</param>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">CSV <c>asistencia-detalle-asignatura-{id}.csv</c>.</response>
    /// <response code="400">Fechas sin zona, <c>desde &gt; hasta</c> o rango mayor de 366 días.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de otro docente.</response>
    /// <response code="422"><c>LIMITE_EXPORTACION</c>.</response>
    [HttpGet("asignaturas/{id:int}/reportes/asistencia-detalle.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult> ReporteAsignaturaDetalleCsv(
        int id,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.ReporteAsignaturaDetalleCsvAsync(id, Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Csv(resultado.Valor!) : this.Problema(resultado);
    }

    /// <summary>CSV de la asistencia de una sesión procesada: una fila por estudiante que estuvo en la reunión (o con ajuste manual), con la explicación.</summary>
    /// <param name="id">Sesión.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">CSV <c>asistencia-sesion-{id}-{yyyyMMdd}.csv</c>.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">No existe, o es de otro docente.</response>
    /// <response code="422"><c>SESION_NO_PROCESADA</c> o <c>LIMITE_EXPORTACION</c>.</response>
    [HttpGet("sesiones/{id:int}/asistencia.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult> SesionCsv(int id, CancellationToken cancellationToken)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.SesionCsvAsync(id, solicitante, cancellationToken);
        return resultado.EsCorrecto ? Csv(resultado.Valor!) : this.Problema(resultado);
    }

    /// <summary>
    /// Historial de asistencia de un estudiante: indicadores por asignatura y registros por inicio real. Un Docente solo
    /// ve las sesiones de sus asignaturas.
    /// </summary>
    /// <param name="id">Estudiante.</param>
    /// <param name="asignaturaId">Solo las de esta asignatura.</param>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">El historial.</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">El estudiante no existe o, para un Docente, no tiene filas en sus asignaturas.</response>
    [HttpGet("estudiantes/{id:int}/historial-asistencia")]
    [ProducesResponseType<HistorialEstudianteResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<HistorialEstudianteResponse>> Historial(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La asignatura debe ser un identificador mayor que cero.")] int? asignaturaId = null,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.HistorialAsync(id, asignaturaId, Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Ok(MapeoReportes.Mapear(resultado.Valor!)) : this.Problema(resultado);
    }

    /// <summary>CSV del historial de un estudiante (una fila por sesión).</summary>
    /// <param name="id">Estudiante.</param>
    /// <param name="asignaturaId">Solo las de esta asignatura.</param>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">CSV <c>historial-asistencia-estudiante-{id}.csv</c>.</response>
    /// <response code="400">Parámetros no válidos.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario es Estudiante.</response>
    /// <response code="404">El estudiante no existe o, para un Docente, no tiene filas en sus asignaturas.</response>
    /// <response code="422"><c>LIMITE_EXPORTACION</c>.</response>
    [HttpGet("estudiantes/{id:int}/historial-asistencia.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult> HistorialCsv(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "La asignatura debe ser un identificador mayor que cero.")] int? asignaturaId = null,
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.HistorialCsvAsync(id, asignaturaId, Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto ? Csv(resultado.Valor!) : this.Problema(resultado);
    }

    private FileContentResult Csv(ArchivoCsv archivo) => File(archivo.Contenido, EscritorCsv.TipoContenido, archivo.NombreArchivo);

    internal static RangoReporte Rango(DateTime? desde, DateTime? hasta)
        => new(ConZonaHorariaAttribute.AUtc(desde), ConZonaHorariaAttribute.AUtc(hasta));
}

/// <summary>Resumen de asistencia del estudiante autenticado (Fase 9). Solo rol Estudiante.</summary>
[ApiController]
[Route("api/estudiantes/me/resumen-asistencia")]
[Authorize(Roles = nameof(RolUsuario.Estudiante))]
public sealed class MiResumenAsistenciaController(ReportesService reportes) : ControllerBase
{
    /// <summary>
    /// Indicadores del estudiante por asignatura (las de matrícula activa y las que tienen asistencias procesadas en el
    /// rango), por código de asignatura.
    /// </summary>
    /// <param name="desde">Inicio real mayor o igual (instante con zona).</param>
    /// <param name="hasta">Inicio real menor estricto (instante con zona).</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <response code="200">Resumen por asignatura (vacío si el usuario no tiene ficha de estudiante).</response>
    /// <response code="400">Fechas sin zona, <c>desde &gt; hasta</c> o rango mayor de 366 días.</response>
    /// <response code="401">Sin token, o token inválido o expirado.</response>
    /// <response code="403">El usuario no es Estudiante.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ResumenAsignaturaEstudianteResponse>>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<ResumenAsignaturaEstudianteResponse>>> Listar(
        [FromQuery, ConZonaHoraria] DateTime? desde = null,
        [FromQuery, ConZonaHoraria] DateTime? hasta = null,
        CancellationToken cancellationToken = default)
    {
        if (User.ObtenerSolicitante() is not { } solicitante)
        {
            return Challenge();
        }

        var resultado = await reportes.MiResumenAsync(ReportesController.Rango(desde, hasta), solicitante, cancellationToken);
        return resultado.EsCorrecto
            ? Ok(resultado.Valor!.Select(MapeoReportes.Mapear).ToList())
            : this.Problema(resultado);
    }
}

/// <summary>Conversión de los resultados de la Fase 9 a los contratos de la API.</summary>
internal static class MapeoReportes
{
    public static ReporteAsignaturaResponse Mapear(ReporteAsignatura r)
        => new(
            Asignatura(r.Asignatura),
            r.Desde,
            r.Hasta,
            r.UmbralRiesgo,
            r.Sesiones.Select(s => new SesionReporteResponse(s.SesionId, s.Titulo, s.InicioRealUtc, s.Total, s.Presentes, s.Tardes, s.Ausentes, s.Justificados, s.PorcentajeAsistencia)).ToList(),
            r.Estudiantes.Select(e => new IndicadoresEstudianteResponse(
                e.EstudianteId,
                e.NumeroCuenta,
                e.NombreCompleto,
                e.MatriculaActiva,
                e.Indicadores.Sesiones,
                e.Indicadores.Presentes,
                e.Indicadores.Tardes,
                e.Indicadores.Ausentes,
                e.Indicadores.Justificados,
                e.Indicadores.PorcentajeAsistencia,
                e.Indicadores.PorcentajeAsistenciaConJustificados,
                e.Indicadores.PromedioConexion,
                e.Indicadores.MinutosConectados,
                e.Indicadores.EnRiesgo)).ToList(),
            new TotalesReporteResponse(
                r.Totales.Sesiones,
                r.Totales.Registros,
                r.Totales.Presentes,
                r.Totales.Tardes,
                r.Totales.Ausentes,
                r.Totales.Justificados,
                r.Totales.PorcentajeAsistencia,
                r.Totales.EstudiantesEnRiesgo));

    public static HistorialEstudianteResponse Mapear(HistorialEstudiante h)
        => new(
            new EstudianteHistorialResponse(h.Estudiante.Id, h.Estudiante.NumeroCuenta, h.Estudiante.NombreCompleto),
            h.PorAsignatura.Select(a => new HistorialAsignaturaResponse(Asignatura(a.Asignatura), Indicadores(a.Indicadores, a.MatriculaActiva))).ToList(),
            h.Registros.Select(r => new RegistroHistorialResponse(
                r.SesionId,
                r.AsignaturaId,
                r.Titulo,
                r.InicioRealUtc,
                r.Estado.ToString(),
                r.PorcentajeConexion,
                r.MinutosConectado,
                r.EsAjusteManual,
                new ExplicacionResponse(r.Explicacion.Codigo, r.Explicacion.Texto))).ToList());

    public static ResumenAsignaturaEstudianteResponse Mapear(ResumenAsignaturaEstudiante r)
        => new(
            new AsignaturaBreveResponse(r.Asignatura.Id, r.Asignatura.Codigo, r.Asignatura.Nombre),
            r.Indicadores.Sesiones,
            r.Indicadores.Presentes,
            r.Indicadores.Tardes,
            r.Indicadores.Ausentes,
            r.Indicadores.Justificados,
            r.Indicadores.PorcentajeAsistencia,
            r.Indicadores.PorcentajeAsistenciaConJustificados,
            r.Indicadores.EnRiesgo);

    private static AsignaturaReporteResponse Asignatura(AsignaturaReporte a) => new(a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo);

    private static IndicadoresResponse Indicadores(Indicadores i, bool matriculaActiva)
        => new(
            i.Sesiones,
            i.Presentes,
            i.Tardes,
            i.Ausentes,
            i.Justificados,
            i.PorcentajeAsistencia,
            i.PorcentajeAsistenciaConJustificados,
            i.PromedioConexion,
            i.MinutosConectados,
            i.EnRiesgo,
            matriculaActiva);
}
