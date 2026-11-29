using System.Globalization;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Reportes;

/// <summary>
/// Reportes, historial y exportación CSV (Fase 9). Solo lectura: se calculan a partir de las filas de
/// <c>Asistencias</c> de sesiones <c>Procesada</c>; las sesiones sin procesar no cuentan.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>La autorización por rol (401/403) la aplica la API. Aquí, una asignatura o sesión de otro docente se trata
/// como inexistente (404). Para un Docente, el historial se limita a las sesiones de sus asignaturas; si no queda
/// ninguna fila → 404.</item>
/// <item>Rango: <c>desde ≤ hasta</c> y como máximo 366 días (400).</item>
/// <item>Los CSV no incluyen correos ni motivos. El log de exportación solo registra el Id del usuario, el recurso y
/// el número de filas.</item>
/// </list>
/// </remarks>
public sealed partial class ReportesService(
    IReportesRepository repositorio,
    IAsistenciasRepository asistencias,
    AsistenciaService asistenciaService,
    IPerfilesAcademicos perfiles,
    IOptions<ReportesOptions> opciones,
    TimeProvider timeProvider,
    ILogger<ReportesService> logger)
{
    /// <summary>Mensaje del 404 de una asignatura.</summary>
    public const string MensajeAsignaturaNoEncontrada = "La asignatura no existe.";

    /// <summary>Mensaje del 404 de un estudiante (o sin filas visibles para el Docente).</summary>
    public const string MensajeEstudianteNoEncontrado = "El estudiante no existe o no tiene asistencias visibles.";

    private static readonly string[] EncabezadosAsignatura =
    [
        "NumeroCuenta", "NombreCompleto", "MatriculaActiva", "Sesiones", "Presentes", "Tardes", "Ausentes", "Justificados",
        "PorcentajeAsistencia", "PorcentajeConJustificados", "PromedioConexion", "MinutosConectados", "EnRiesgo",
    ];

    private static readonly string[] EncabezadosSesion =
    [
        "SesionClaseId", "CodigoAsignatura", "Seccion", "Periodo", "FechaClase",
        "NumeroCuenta", "NombreCompleto", "Estado", "PrimeraEntradaUtc", "UltimaSalidaUtc", "MinutosConectado",
        "PorcentajeConexion", "Reconexiones", "AjusteManual", "Explicacion",
    ];

    private static readonly string[] EncabezadosHistorial =
    [
        "Asignatura", "Sesion", "InicioRealUtc", "Estado", "PorcentajeConexion", "MinutosConectado", "AjusteManual", "Explicacion",
    ];

    // ------------------------------------------------------------------ Asignatura

    /// <summary>Reporte de asistencia de una asignatura: sesiones, estudiantes (por número de cuenta) y totales.</summary>
    public async Task<Resultado<ReporteAsignatura>> ReporteAsignaturaAsync(
        int asignaturaId,
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);

        // 400
        if (ValidarRango<ReporteAsignatura>(rango) is { } invalido)
        {
            return invalido;
        }

        // 404
        var asignatura = await AsignaturaVisibleAsync(asignaturaId, solicitante, cancellationToken);
        if (asignatura is null)
        {
            return Resultado<ReporteAsignatura>.NoEncontrado(MensajeAsignaturaNoEncontrada);
        }

        var registros = await repositorio.ListarRegistrosAsync(
            new FiltroRegistrosReporte(asignaturaId, null, null, rango.DesdeUtc, rango.HastaUtc),
            cancellationToken);
        var estudiantes = await repositorio.ObtenerEstudiantesAsync(registros.Select(r => r.EstudianteId).Distinct().ToList(), asignaturaId, cancellationToken);
        var umbral = Umbral;

        var sesiones = registros
            .GroupBy(r => r.SesionId)
            .Select(g =>
            {
                var primero = g.First();
                var ind = CalculadorIndicadores.Calcular(g.Select(Registro), umbral);
                return new SesionReporte(g.Key, primero.Titulo, primero.InicioRealUtc, ind.Sesiones, ind.Presentes, ind.Tardes, ind.Ausentes, ind.Justificados, ind.PorcentajeAsistencia);
            })
            .OrderBy(s => s.InicioRealUtc)
            .ThenBy(s => s.SesionId)
            .ToList();

        var porEstudiante = registros
            .GroupBy(r => r.EstudianteId)
            .Select(g =>
            {
                estudiantes.TryGetValue(g.Key, out var e);
                return new IndicadoresEstudiante(
                    g.Key,
                    e?.NumeroCuenta ?? string.Empty,
                    e?.NombreCompleto ?? string.Empty,
                    e?.MatriculaActiva ?? false,
                    CalculadorIndicadores.Calcular(g.Select(Registro), umbral));
            })
            .OrderBy(i => i.NumeroCuenta, StringComparer.Ordinal)
            .ThenBy(i => i.EstudianteId)
            .ToList();

        var global = CalculadorIndicadores.Calcular(registros.Select(Registro), umbral);
        var totales = new TotalesReporte(
            sesiones.Count,
            global.Sesiones,
            global.Presentes,
            global.Tardes,
            global.Ausentes,
            global.Justificados,
            global.PorcentajeAsistencia,
            porEstudiante.Count(i => i.Indicadores.EnRiesgo));

        return Resultado<ReporteAsignatura>.Ok(new ReporteAsignatura(
            asignatura, rango.DesdeUtc, rango.HastaUtc, CalculadorIndicadores.D2(umbral), sesiones, porEstudiante, totales));
    }

    /// <summary>CSV del reporte de una asignatura: una fila por estudiante.</summary>
    public async Task<Resultado<ArchivoCsv>> ReporteAsignaturaCsvAsync(
        int asignaturaId,
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        var reporte = await ReporteAsignaturaAsync(asignaturaId, rango, solicitante, cancellationToken);
        if (!reporte.EsCorrecto)
        {
            return reporte.Como<ArchivoCsv>();
        }

        var filas = reporte.Valor!.Estudiantes
            .Select(e => new object?[]
            {
                e.NumeroCuenta, e.NombreCompleto, e.MatriculaActiva, e.Indicadores.Sesiones, e.Indicadores.Presentes,
                e.Indicadores.Tardes, e.Indicadores.Ausentes, e.Indicadores.Justificados, e.Indicadores.PorcentajeAsistencia,
                e.Indicadores.PorcentajeAsistenciaConJustificados, e.Indicadores.PromedioConexion,
                e.Indicadores.MinutosConectados, e.Indicadores.EnRiesgo,
            })
            .ToList();

        return Exportar(solicitante, "asignatura", asignaturaId, EncabezadosAsignatura, filas, Nombre($"asistencia-asignatura-{asignaturaId}.csv"));
    }


    // ------------------------------------------------------------------ Detalle por fecha

    private static readonly string[] EncabezadosDetalle =
    [
        "Fecha", "Hora", "Sesion", "NumeroCuenta", "NombreCompleto", "Estado", "PrimeraEntradaUtc",
        "MinutosConectado", "PorcentajeConexion", "AjusteManual",
    ];

    /// <summary>
    /// CSV de detalle de una asignatura: una fila por estudiante y por sesión procesada, con la fecha y la hora de la
    /// clase en la zona académica (America/Tegucigalpa). El reporte resumido por estudiante no cambia.
    /// </summary>
    public async Task<Resultado<ArchivoCsv>> ReporteAsignaturaDetalleCsvAsync(
        int asignaturaId,
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);
        ArgumentNullException.ThrowIfNull(solicitante);

        if (ValidarRango<ArchivoCsv>(rango) is { } invalido)
        {
            return invalido;
        }

        if (await AsignaturaVisibleAsync(asignaturaId, solicitante, cancellationToken) is null)
        {
            return Resultado<ArchivoCsv>.NoEncontrado(MensajeAsignaturaNoEncontrada);
        }

        var registros = await repositorio.ListarRegistrosAsync(
            new FiltroRegistrosReporte(asignaturaId, null, null, rango.DesdeUtc, rango.HastaUtc),
            cancellationToken);
        var estudiantes = await repositorio.ObtenerEstudiantesAsync(registros.Select(r => r.EstudianteId).Distinct().ToList(), asignaturaId, cancellationToken);
        var zona = ZonaHorariaAcademica.Resolver(SesionesOptions.ZonaHorariaPorDefecto) ?? TimeZoneInfo.Utc;

        var filas = registros
            .Select(r => (Registro: r, Estudiante: estudiantes.TryGetValue(r.EstudianteId, out var e) ? e : null))
            .OrderBy(x => x.Registro.InicioRealUtc)
            .ThenBy(x => x.Registro.SesionId)
            .ThenBy(x => x.Estudiante?.NumeroCuenta ?? string.Empty, StringComparer.Ordinal)
            .Select(x =>
            {
                var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(x.Registro.InicioRealUtc, DateTimeKind.Utc), zona);
                return (IReadOnlyList<object?>)new object?[]
                {
                    local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), local.ToString("HH:mm", CultureInfo.InvariantCulture),
                    x.Registro.Titulo, x.Estudiante?.NumeroCuenta ?? string.Empty, x.Estudiante?.NombreCompleto ?? string.Empty,
                    x.Registro.Estado.ToString(), x.Registro.PrimeraEntradaUtc, x.Registro.MinutosConectado,
                    x.Registro.PorcentajeConexion, x.Registro.EsAjusteManual,
                };
            })
            .ToList();

        return Exportar(solicitante, "asignatura-detalle", asignaturaId, EncabezadosDetalle, filas, Nombre($"asistencia-detalle-asignatura-{asignaturaId}.csv"));
    }
    // ------------------------------------------------------------------ Sesión

    /// <summary>CSV de la asistencia de una sesión procesada: una fila por estudiante, con la explicación.</summary>
    public async Task<Resultado<ArchivoCsv>> SesionCsvAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 404 y 422 SESION_NO_PROCESADA: mismas reglas que GET /api/sesiones/{id}/asistencia (Fase 8).
        var listado = await asistenciaService.ListarAsync(sesionId, solicitante, cancellationToken);
        if (!listado.EsCorrecto)
        {
            return listado.Como<ArchivoCsv>();
        }

        var sesion = await asistencias.ObtenerSesionAsync(sesionId, cancellationToken);
        var inicio = sesion?.InicioRealUtc ?? Ahora();
        var fecha = inicio.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var asignatura = sesion is null ? null : await repositorio.ObtenerAsignaturaAsync(sesion.AsignaturaId, cancellationToken);
        var zona = ZonaHorariaAcademica.Resolver(SesionesOptions.ZonaHorariaPorDefecto) ?? TimeZoneInfo.Utc;
        var fechaClase = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(inicio, DateTimeKind.Utc), zona)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Una fila por estudiante matriculado en la sesión (incluye a quienes no se conectaron: Ausente), con los datos
        // de la sesión y de la asignatura al inicio, para importarla en el portal de catedráticos.
        var filas = listado.Valor!
            .Select(f => new object?[]
            {
                sesionId, asignatura?.Codigo ?? string.Empty, asignatura?.Seccion ?? string.Empty, asignatura?.Periodo ?? string.Empty, fechaClase,
                f.NumeroCuenta, f.NombreCompleto, f.Estado.ToString(), f.PrimeraEntradaUtc, f.UltimaSalidaUtc,
                f.MinutosConectado, f.PorcentajeConexion, f.NumeroReconexiones, f.EsAjusteManual, f.Explicacion.Texto,
            })
            .ToList();

        return Exportar(solicitante, "sesion", sesionId, EncabezadosSesion, filas, Nombre($"asistencia-sesion-{sesionId}-{fecha}.csv"));
    }

    // ------------------------------------------------------------------ Historial

    /// <summary>
    /// Historial de asistencia de un estudiante: indicadores por asignatura y registros (por inicio real). Un Docente
    /// solo ve las sesiones de sus asignaturas; si no queda ninguna fila → 404.
    /// </summary>
    public async Task<Resultado<HistorialEstudiante>> HistorialAsync(
        int estudianteId,
        int? asignaturaId,
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (ValidarRango<HistorialEstudiante>(rango) is { } invalido)
        {
            return invalido;
        }

        // 404
        var estudiante = estudianteId > 0 ? await repositorio.ObtenerEstudianteAsync(estudianteId, cancellationToken) : null;
        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, cancellationToken);
        if (estudiante is null || sinAcceso)
        {
            return Resultado<HistorialEstudiante>.NoEncontrado(MensajeEstudianteNoEncontrado);
        }

        var registros = await repositorio.ListarRegistrosAsync(
            new FiltroRegistrosReporte(asignaturaId, estudianteId, docenteId, rango.DesdeUtc, rango.HastaUtc),
            cancellationToken);
        if (docenteId is not null && registros.Count == 0)
        {
            return Resultado<HistorialEstudiante>.NoEncontrado(MensajeEstudianteNoEncontrado);
        }

        var asignaturas = (await repositorio.ObtenerAsignaturasAsync(registros.Select(r => r.AsignaturaId).Distinct().ToList(), cancellationToken))
            .ToDictionary(a => a.Id);
        var activas = (await repositorio.ListarAsignaturasConMatriculaActivaAsync(estudianteId, cancellationToken)).ToHashSet();
        var umbral = Umbral;

        var porAsignatura = registros
            .GroupBy(r => r.AsignaturaId)
            .Where(g => asignaturas.ContainsKey(g.Key))
            .Select(g => new HistorialAsignatura(asignaturas[g.Key], activas.Contains(g.Key), CalculadorIndicadores.Calcular(g.Select(Registro), umbral)))
            .OrderBy(h => h.Asignatura.Codigo, StringComparer.Ordinal)
            .ThenBy(h => h.Asignatura.Id)
            .ToList();

        var detalle = registros
            .OrderBy(r => r.InicioRealUtc)
            .ThenBy(r => r.SesionId)
            .Select(r => new RegistroHistorial(
                r.SesionId,
                r.AsignaturaId,
                asignaturas.TryGetValue(r.AsignaturaId, out var a) ? a.Codigo : string.Empty,
                r.Titulo,
                r.InicioRealUtc,
                r.Estado,
                CalculadorIndicadores.D2(r.PorcentajeConexion),
                CalculadorIndicadores.D2(r.MinutosConectado),
                r.EsAjusteManual,
                Explicar(r)))
            .ToList();

        return Resultado<HistorialEstudiante>.Ok(new HistorialEstudiante(estudiante, porAsignatura, detalle));
    }

    /// <summary>CSV del historial de un estudiante: una fila por sesión.</summary>
    public async Task<Resultado<ArchivoCsv>> HistorialCsvAsync(
        int estudianteId,
        int? asignaturaId,
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        var historial = await HistorialAsync(estudianteId, asignaturaId, rango, solicitante, cancellationToken);
        if (!historial.EsCorrecto)
        {
            return historial.Como<ArchivoCsv>();
        }

        var filas = historial.Valor!.Registros
            .Select(r => new object?[]
            {
                r.AsignaturaCodigo, r.Titulo, r.InicioRealUtc, r.Estado.ToString(), r.PorcentajeConexion, r.MinutosConectado,
                r.EsAjusteManual, r.Explicacion.Texto,
            })
            .ToList();

        return Exportar(solicitante, "historial-estudiante", estudianteId, EncabezadosHistorial, filas, Nombre($"historial-asistencia-estudiante-{estudianteId}.csv"));
    }

    // ------------------------------------------------------------------ Estudiante

    /// <summary>
    /// Resumen del estudiante autenticado por asignatura: las de matrícula Activa y las que tienen filas en el rango
    /// (por código). Sin ficha de estudiante, lista vacía.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<ResumenAsignaturaEstudiante>>> MiResumenAsync(
        RangoReporte rango,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);
        ArgumentNullException.ThrowIfNull(solicitante);

        if (ValidarRango<IReadOnlyList<ResumenAsignaturaEstudiante>>(rango) is { } invalido)
        {
            return invalido;
        }

        var perfil = solicitante.Rol == RolUsuario.Estudiante
            ? await perfiles.ObtenerEstudiantePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken)
            : null;
        if (perfil is null)
        {
            return Resultado<IReadOnlyList<ResumenAsignaturaEstudiante>>.Ok([]);
        }

        var registros = await repositorio.ListarRegistrosAsync(
            new FiltroRegistrosReporte(null, perfil.Id, null, rango.DesdeUtc, rango.HastaUtc),
            cancellationToken);
        var activas = await repositorio.ListarAsignaturasConMatriculaActivaAsync(perfil.Id, cancellationToken);
        var ids = registros.Select(r => r.AsignaturaId).Concat(activas).Distinct().ToList();
        var asignaturas = await repositorio.ObtenerAsignaturasAsync(ids, cancellationToken);
        var umbral = Umbral;

        var lista = asignaturas
            .Select(a => new ResumenAsignaturaEstudiante(
                a,
                CalculadorIndicadores.Calcular(registros.Where(r => r.AsignaturaId == a.Id).Select(Registro), umbral)))
            .OrderBy(r => r.Asignatura.Codigo, StringComparer.Ordinal)
            .ThenBy(r => r.Asignatura.Id)
            .ToList();
        return Resultado<IReadOnlyList<ResumenAsignaturaEstudiante>>.Ok(lista);
    }

    // ------------------------------------------------------------------ Utilidades

    private decimal Umbral => opciones.Value.UmbralRiesgoPorcentaje;

    private static RegistroIndicador Registro(RegistroReporte r) => new(r.Estado, r.PorcentajeConexion, r.MinutosConectado);

    private static Explicacion Explicar(RegistroReporte r)
        => ExplicacionAsistencia.Generar(
            new ParametrosMotor(r.InicioRealUtc, r.FinRealUtc, r.ToleranciaMinutos, r.PorcentajeMinimo),
            new ValoresExplicacion(r.Estado, r.EsAjusteManual, r.PrimeraEntradaUtc, r.MinutosConectado, r.PorcentajeConexion));

    /// <summary>400 si <c>desde &gt; hasta</c> o el rango supera 366 días.</summary>
    private static Resultado<T>? ValidarRango<T>(RangoReporte rango)
    {
        if (rango.DesdeUtc is { } desde && rango.HastaUtc is { } hasta)
        {
            if (desde > hasta)
            {
                return Validacion<T>("Desde", "La fecha 'desde' no puede ser posterior a 'hasta'.");
            }

            if (hasta - desde > TimeSpan.FromDays(CodigosReportes.RangoMaximoDias))
            {
                return Validacion<T>("Hasta", string.Create(CultureInfo.InvariantCulture, $"El rango no puede superar {CodigosReportes.RangoMaximoDias} días."));
            }
        }

        return null;
    }

    private Resultado<ArchivoCsv> Exportar(
        Solicitante solicitante,
        string recurso,
        int recursoId,
        IReadOnlyList<string> encabezados,
        IReadOnlyList<IReadOnlyList<object?>> filas,
        string nombre)
    {
        if (filas.Count > EscritorCsv.MaxFilas)
        {
            return Resultado<ArchivoCsv>.NoProcesable(
                string.Create(CultureInfo.InvariantCulture, $"La exportación tendría {filas.Count} filas y el máximo es {EscritorCsv.MaxFilas}. Acote el rango de fechas."),
                CodigosReportes.LimiteExportacion);
        }

        var contenido = EscritorCsv.Escribir(encabezados, filas);
        LogExportacion(logger, solicitante.UsuarioId, recurso, recursoId, filas.Count);
        return Resultado<ArchivoCsv>.Ok(new ArchivoCsv(contenido, nombre, filas.Count));
    }

    private static string Nombre(FormattableString nombre) => nombre.ToString(CultureInfo.InvariantCulture);

    /// <summary>Asignatura visible para el solicitante (Administrador, o el Docente actual), o <c>null</c>.</summary>
    private async Task<AsignaturaReporte?> AsignaturaVisibleAsync(int asignaturaId, Solicitante solicitante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var asignatura = asignaturaId > 0 ? await repositorio.ObtenerAsignaturaAsync(asignaturaId, ct) : null;
        if (asignatura is null)
        {
            return null;
        }

        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, ct);
        return !sinAcceso && (docenteId is null || docenteId == asignatura.DocenteId) ? asignatura : null;
    }

    private static Resultado<T> Validacion<T>(string propiedad, string mensaje)
        => Resultado<T>.Validacion(new Dictionary<string, string[]> { [propiedad] = [mensaje] });

    private DateTime Ahora() => timeProvider.GetUtcNow().UtcDateTime;

    [LoggerMessage(EventId = 9001, Level = LogLevel.Information, Message = "Exportacion CSV. UsuarioId={UsuarioId}, Recurso={Recurso}, RecursoId={RecursoId}, Filas={Filas}")]
    private static partial void LogExportacion(ILogger logger, int usuarioId, string recurso, int recursoId, int filas);
}
