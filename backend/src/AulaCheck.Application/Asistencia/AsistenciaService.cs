using System.Globalization;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Asistencia;

using AsistenciaEntidad = AulaCheck.Domain.Entities.Academico.Asistencia;

/// <summary>
/// Proceso de asistencia, recálculo, consultas y ajustes manuales (Fase 8). Los intervalos de conexión vienen de las
/// participaciones (hoy alimentadas por un SIMULADOR de Zoom); el motor no conoce ninguna integración.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>La autorización por rol (401/403) la aplica la API. Aquí, una sesión de otro docente se trata como
/// inexistente (404).</item>
/// <item>Orden: 400 → 404 → 409 (estado de la sesión) → 422 → 409 (concurrencia). Las comprobaciones se repiten
/// dentro del bloqueo con datos releídos.</item>
/// <item>Procesar, recalcular y ajustar toman el bloqueo de la ingesta de la sesión (<c>AulaCheck:Zoom:Sesion:{id}</c>,
/// 10 s; si no se obtiene, 409 <c>OPERACION_CONCURRENTE</c>). Filas, transición (<c>UPDATE … WHERE Estado =
/// 'Finalizada'</c>) y auditoría van en una sola transacción.</item>
/// <item>Los logs solo registran identificadores, conteos y códigos: nunca nombres, correos ni motivos.</item>
/// </list>
/// </remarks>
public sealed partial class AsistenciaService(
    IAsistenciasRepository repositorio,
    ISesionesClaseRepository sesiones,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IEjecucionSerializada ejecucion,
    IOptions<AsistenciaOptions> opcionesAsistencia,
    IOptions<ZoomOptions> opcionesZoom,
    TimeProvider timeProvider,
    ILogger<AsistenciaService> logger)
{
    /// <summary>Espera máxima del bloqueo de la sesión.</summary>
    public static readonly TimeSpan EsperaBloqueo = TimeSpan.FromMilliseconds(10_000);

    /// <summary>Longitud máxima del motivo de un ajuste.</summary>
    public const int MotivoMaxLength = AsistenciaEntidad.LongitudMaximaTexto;

    /// <summary>Mensaje del 404 de una sesión.</summary>
    public const string MensajeSesionNoEncontrada = "La sesión no existe.";

    /// <summary>Mensaje del 404 de la asistencia de un estudiante.</summary>
    public const string MensajeAsistenciaNoEncontrada = "El estudiante no tiene asistencia registrada en la sesión.";

    /// <summary>Mensaje del 404 cuando una fila de asistencia que se iba a actualizar dejó de existir.</summary>
    public const string MensajeFilaInexistente = "Una fila de asistencia de la sesión dejó de existir mientras se guardaba.";

    /// <summary>Mensaje del 409 <c>OPERACION_CONCURRENTE</c>.</summary>
    public const string MensajeOperacionConcurrente =
        "Hay otra operación en curso sobre esta sesión. Reintente en unos segundos.";

    // ------------------------------------------------------------------ Vista previa, proceso y recálculo

    /// <summary>
    /// Calcula la asistencia sin escribir nada. Admite sesiones <c>Finalizada</c> (dentro del margen, con la advertencia
    /// <c>MARGEN_EVENTOS_PENDIENTE</c>) y <c>Procesada</c> (lo que haría un recálculo, sin tocar los ajustes manuales).
    /// </summary>
    public async Task<Resultado<VistaPreviaAsistencia>> VistaPreviaAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<VistaPreviaAsistencia>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 422
        if (sesion.Estado is not (EstadoSesion.Finalizada or EstadoSesion.Procesada) || Parametros(sesion) is not { } parametros)
        {
            return Resultado<VistaPreviaAsistencia>.NoProcesable(
                Texto($"La sesión está en estado '{sesion.Estado}': la vista previa solo está disponible para sesiones finalizadas o procesadas."),
                CodigosAsistencia.SesionNoFinalizada);
        }

        var existentes = await repositorio.ListarAsistenciasAsync(sesionId, paraActualizar: false, cancellationToken);
        var aplicacion = await CalcularYAplicarAsync(sesion, parametros, existentes, Ahora(), cancellationToken);
        var filas = await FilasAsync(aplicacion.Todas, parametros, cancellationToken);

        var advertencias = new List<string>();
        if (sesion.Estado == EstadoSesion.Finalizada && Ahora() < DisponibleDesde(sesion))
        {
            advertencias.Add(CodigosAsistencia.MargenEventosPendiente);
        }

        return Resultado<VistaPreviaAsistencia>.Ok(new VistaPreviaAsistencia(Resumen(sesion, parametros, filas), filas, advertencias));
    }

    /// <summary>
    /// Procesa la asistencia (<c>Finalizada → Procesada</c>, solo manual): exige que haya terminado el margen de eventos
    /// tardíos y, para una sesión corta, el rol Administrador y <paramref name="confirmarSesionCorta"/>.
    /// </summary>
    public async Task<Resultado<AsistenciaSesion>> ProcesarAsync(
        int sesionId,
        bool confirmarSesionCorta,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<AsistenciaSesion>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 409 (estado) y 422
        if (VerificarProceso<AsistenciaSesion>(sesion, confirmarSesionCorta, solicitante) is { } rechazo)
        {
            return rechazo;
        }

        // 409 (concurrencia)
        var docenteId = sesion.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var procesado = await ProcesarEnBloqueoAsync(sesionId, docenteId, confirmarSesionCorta, solicitante, ct);
                return new TrabajoExclusivo<Resultado<AsistenciaSesion>>(procesado.EsCorrecto, procesado);
            },
            cancellationToken);

        if (Concurrente<AsistenciaSesion, AsistenciaSesion>(ejecutada, out var resultado) is { } fallo)
        {
            return fallo;
        }

        var r = resultado.Valor!.Resumen;
        LogProcesada(logger, sesionId, r.Total, r.Presentes, r.Tardes, r.Ausentes);
        return resultado;
    }

    /// <summary>
    /// Recalcula la asistencia de una sesión <c>Procesada</c> con las participaciones vigentes. Conserva el estado de
    /// las filas manuales (solo actualiza sus métricas) y las filas de estudiantes fuera del universo. Es idempotente.
    /// </summary>
    public async Task<Resultado<ResultadoRecalculo>> RecalcularAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ResultadoRecalculo>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 422
        if (NoProcesada<ResultadoRecalculo>(sesion) is { } noProcesada)
        {
            return noProcesada;
        }

        // 409 (concurrencia)
        var docenteId = sesion.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var recalculado = await RecalcularEnBloqueoAsync(sesionId, docenteId, solicitante, ct);
                return new TrabajoExclusivo<Resultado<ResultadoRecalculo>>(recalculado.EsCorrecto, recalculado);
            },
            cancellationToken);

        if (Concurrente<ResultadoRecalculo, ResultadoRecalculo>(ejecutada, out var resultado) is { } fallo)
        {
            return fallo;
        }

        var v = resultado.Valor!;
        LogRecalculada(logger, sesionId, v.Nuevas, v.Actualizadas, v.SinCambios, v.ManualesConservadas, v.CambiosDeEstado.Count);
        return resultado;
    }

    // ------------------------------------------------------------------ Consultas

    /// <summary>Filas de asistencia de una sesión procesada, por número de cuenta.</summary>
    public async Task<Resultado<IReadOnlyList<FilaAsistencia>>> ListarAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var leida = await LeerProcesadaAsync(sesionId, solicitante, cancellationToken);
        return leida.EsCorrecto
            ? Resultado<IReadOnlyList<FilaAsistencia>>.Ok(leida.Valor!.Filas)
            : leida.Como<IReadOnlyList<FilaAsistencia>>();
    }

    /// <summary>Resumen de la asistencia de una sesión procesada.</summary>
    public async Task<Resultado<ResumenAsistencia>> ResumenAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var leida = await LeerProcesadaAsync(sesionId, solicitante, cancellationToken);
        return leida.EsCorrecto ? Resultado<ResumenAsistencia>.Ok(leida.Valor!.Resumen) : leida.Como<ResumenAsistencia>();
    }

    /// <summary>Historial de ajustes manuales de un estudiante en la sesión, en orden cronológico.</summary>
    public async Task<Resultado<IReadOnlyList<AjusteAsistenciaLectura>>> ListarAjustesAsync(
        int sesionId,
        int estudianteId,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<IReadOnlyList<AjusteAsistenciaLectura>>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (estudianteId <= 0 || !await repositorio.ExisteAsistenciaAsync(sesionId, estudianteId, cancellationToken))
        {
            return Resultado<IReadOnlyList<AjusteAsistenciaLectura>>.NoEncontrado(MensajeAsistenciaNoEncontrada);
        }

        return Resultado<IReadOnlyList<AjusteAsistenciaLectura>>.Ok(await repositorio.ListarAjustesAsync(sesionId, estudianteId, cancellationToken));
    }

    /// <summary>
    /// Asistencias del estudiante autenticado en sesiones <c>Procesada</c> (paginado). Sin ficha de estudiante, página
    /// vacía. No incluye el motivo de los ajustes.
    /// </summary>
    public async Task<Pagina<MiAsistencia>> ListarMiasAsync(
        int pagina,
        int tamano,
        int? asignaturaId,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var estudiante = solicitante.Rol == RolUsuario.Estudiante
            ? await perfiles.ObtenerEstudiantePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken)
            : null;
        if (estudiante is null)
        {
            return Pagina<MiAsistencia>.Vacia(pagina, tamano);
        }

        var leidas = await repositorio.ListarDelEstudianteAsync(new FiltroMisAsistencias(estudiante.Id, asignaturaId, pagina, tamano), cancellationToken);
        var items = leidas.Items
            .Select(m =>
            {
                var parametros = new ParametrosMotor(m.InicioRealUtc, m.FinRealUtc, m.ToleranciaMinutos, m.PorcentajeMinimo);
                var explicacion = ExplicacionAsistencia.Generar(
                    parametros,
                    new ValoresExplicacion(m.Estado, m.EsAjusteManual, m.PrimeraEntradaUtc, m.MinutosConectado, m.PorcentajeConexion));
                return new MiAsistencia(
                    m.SesionId,
                    m.AsignaturaId,
                    m.AsignaturaCodigo,
                    m.AsignaturaNombre,
                    m.Titulo,
                    m.InicioRealUtc,
                    m.Estado,
                    m.PorcentajeConexion,
                    m.MinutosConectado,
                    m.EsAjusteManual,
                    explicacion);
            })
            .ToList();
        return new Pagina<MiAsistencia>(items, leidas.Total, leidas.NumeroPagina, leidas.Tamano);
    }

    // ------------------------------------------------------------------ Ajuste manual

    /// <summary>
    /// Ajusta manualmente el estado de la asistencia de un estudiante en una sesión <c>Procesada</c>. Registra el ajuste
    /// (anterior, nuevo, motivo, usuario y fecha) en la misma transacción. Se permiten ajustes sucesivos.
    /// </summary>
    public async Task<Resultado<FilaAsistencia>> AjustarAsync(
        int sesionId,
        int estudianteId,
        EstadoAsistencia estado,
        string? motivo,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        var errores = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(estado))
        {
            errores["Estado"] = ["El estado debe ser 'Presente', 'Tarde', 'Ausente' o 'Justificado'."];
        }

        var motivoNormalizado = motivo?.Trim();
        if (string.IsNullOrEmpty(motivoNormalizado) || motivoNormalizado.Length > MotivoMaxLength)
        {
            errores["Motivo"] = [Texto($"El motivo es obligatorio y no puede superar {MotivoMaxLength} caracteres.")];
        }

        if (errores.Count > 0)
        {
            return Resultado<FilaAsistencia>.Validacion(errores);
        }

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<FilaAsistencia>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 422 (estado de la sesión), 404 (fila) y 422 (mismo estado)
        if (await VerificarAjusteAsync(sesion, estudianteId, estado, cancellationToken) is { } rechazo)
        {
            return rechazo;
        }

        // 409 (concurrencia)
        var docenteId = sesion.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var ajustado = await AjustarEnBloqueoAsync(sesionId, docenteId, estudianteId, estado, motivoNormalizado!, solicitante, ct);
                return new TrabajoExclusivo<Resultado<FilaAsistencia>>(ajustado.EsCorrecto, ajustado);
            },
            cancellationToken);

        if (Concurrente<FilaAsistencia, FilaAsistencia>(ejecutada, out var resultado) is { } fallo)
        {
            return fallo;
        }

        LogAjuste(logger, sesionId, estudianteId, estado.ToString());
        return resultado;
    }

    // ------------------------------------------------------------------ Trabajo dentro del bloqueo

    private async Task<Resultado<AsistenciaSesion>> ProcesarEnBloqueoAsync(
        int sesionId,
        int docenteId,
        bool confirmarSesionCorta,
        Solicitante solicitante,
        CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<AsistenciaSesion>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.DocenteId != docenteId)
        {
            // La asignatura cambió de docente mientras se esperaba el bloqueo.
            return Resultado<AsistenciaSesion>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (VerificarProceso<AsistenciaSesion>(sesion, confirmarSesionCorta, solicitante) is { } rechazo)
        {
            return rechazo;
        }

        var parametros = Parametros(sesion)!;
        var ahora = Ahora();
        var existentes = await repositorio.ListarAsistenciasAsync(sesionId, paraActualizar: true, ct);
        var aplicacion = await CalcularYAplicarAsync(sesion, parametros, existentes, ahora, ct);
        foreach (var nueva in aplicacion.Nuevas)
        {
            repositorio.AgregarAsistencia(nueva);
        }

        // Transición atómica: UPDATE … WHERE Estado = 'Finalizada'.
        if (await repositorio.MarcarProcesadaAsync(sesionId, ct) == 0)
        {
            var actual = await sesiones.ObtenerEstadoAsync(sesionId, ct);
            return actual is { } estado
                ? TransicionNoPermitida<AsistenciaSesion>(estado)
                : Resultado<AsistenciaSesion>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var filas = await FilasAsync(aplicacion.Todas, parametros, ct);
        var procesada = sesion with { Estado = EstadoSesion.Procesada };
        var resumen = Resumen(procesada, parametros, filas);
        sesiones.AgregarAuditoria(new AuditoriaSesion(
            sesionId,
            AccionAuditoriaSesion.AsistenciaProcesada,
            solicitante.UsuarioId,
            ahora,
            DetalleAuditoriaSesion.AsistenciaProcesada(Totales(filas), resumen.DuracionRealMinutos, EsSesionCorta(sesion), confirmarSesionCorta)));

        return await GuardarAsync<AsistenciaSesion>(sesionId, MensajeFilaInexistente, ct) ?? Resultado<AsistenciaSesion>.Ok(new AsistenciaSesion(resumen, filas));
    }

    private async Task<Resultado<ResultadoRecalculo>> RecalcularEnBloqueoAsync(int sesionId, int docenteId, Solicitante solicitante, CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<ResultadoRecalculo>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.DocenteId != docenteId)
        {
            return Resultado<ResultadoRecalculo>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (NoProcesada<ResultadoRecalculo>(sesion) is { } noProcesada)
        {
            return noProcesada;
        }

        var parametros = Parametros(sesion)!;
        var ahora = Ahora();
        var existentes = await repositorio.ListarAsistenciasAsync(sesionId, paraActualizar: true, ct);
        var aplicacion = await CalcularYAplicarAsync(sesion, parametros, existentes, ahora, ct);
        foreach (var nueva in aplicacion.Nuevas)
        {
            repositorio.AgregarAsistencia(nueva);
        }

        var resultado = new ResultadoRecalculo(
            Totales(aplicacion.Todas.Select(a => a.Estado)),
            aplicacion.Nuevas.Count,
            aplicacion.Actualizadas,
            aplicacion.SinCambios,
            aplicacion.ManualesConservadas,
            aplicacion.CambiosDeEstado);

        sesiones.AgregarAuditoria(new AuditoriaSesion(
            sesionId,
            AccionAuditoriaSesion.AsistenciaRecalculada,
            solicitante.UsuarioId,
            ahora,
            DetalleAuditoriaSesion.AsistenciaRecalculada(resultado)));

        return await GuardarAsync<ResultadoRecalculo>(sesionId, MensajeFilaInexistente, ct) ?? Resultado<ResultadoRecalculo>.Ok(resultado);
    }

    private async Task<Resultado<FilaAsistencia>> AjustarEnBloqueoAsync(
        int sesionId,
        int docenteId,
        int estudianteId,
        EstadoAsistencia estado,
        string motivo,
        Solicitante solicitante,
        CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<FilaAsistencia>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.DocenteId != docenteId)
        {
            return Resultado<FilaAsistencia>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (NoProcesada<FilaAsistencia>(sesion) is { } noProcesada)
        {
            return noProcesada;
        }

        var asistencia = await repositorio.ObtenerAsistenciaParaActualizarAsync(sesionId, estudianteId, ct);
        if (asistencia is null)
        {
            return Resultado<FilaAsistencia>.NoEncontrado(MensajeAsistenciaNoEncontrada);
        }

        if (asistencia.Estado == estado)
        {
            return EstadoSinCambio(estado);
        }

        try
        {
            asistencia.AjustarManualmente(estado, motivo, solicitante.UsuarioId, Ahora());
        }
        catch (ArgumentException ex)
        {
            return Resultado<FilaAsistencia>.Validacion(ex);
        }

        if (await GuardarAsync<FilaAsistencia>(sesionId, MensajeAsistenciaNoEncontrada, ct) is { } fallo)
        {
            return fallo;
        }

        var filas = await FilasAsync([asistencia], Parametros(sesion)!, ct);
        return Resultado<FilaAsistencia>.Ok(filas[0]);
    }

    // ------------------------------------------------------------------ Cálculo

    /// <summary>
    /// Ejecuta el motor con el universo vigente y aplica el resultado a las filas existentes (en memoria): crea las
    /// nuevas, actualiza las automáticas, conserva el estado de las manuales y deja intactas las que quedaron fuera del
    /// universo. No agrega nada al repositorio.
    /// </summary>
    private async Task<AplicacionCalculo> CalcularYAplicarAsync(
        SesionParaAsistencia sesion,
        ParametrosMotor parametros,
        List<AsistenciaEntidad> existentes,
        DateTime ahora,
        CancellationToken ct)
    {
        var matriculados = await repositorio.ListarEstudiantesConMatriculaActivaAsync(sesion.AsignaturaId, ct);
        var intervalos = await repositorio.ListarIntervalosAsync(sesion.Id, ct);
        var motor = MotorAsistencia.Calcular(parametros, matriculados, intervalos);

        var porEstudiante = existentes.ToDictionary(a => a.EstudianteId);
        var nuevas = new List<AsistenciaEntidad>();
        var cambios = new List<CambioEstadoAsistencia>();
        int actualizadas = 0, sinCambios = 0, manuales = 0;
        foreach (var c in motor.Filas)
        {
            if (!porEstudiante.TryGetValue(c.EstudianteId, out var fila))
            {
                nuevas.Add(new AsistenciaEntidad(
                    sesion.Id, c.EstudianteId, c.Estado, c.PrimeraEntradaUtc, c.UltimaSalidaUtc, c.MinutosConectado, c.PorcentajeConexion, c.NumeroReconexiones, ahora));
                continue;
            }

            if (fila.EsAjusteManual)
            {
                manuales++;
            }

            var anterior = fila.Estado;
            if (fila.AplicarCalculo(c.Estado, c.PrimeraEntradaUtc, c.UltimaSalidaUtc, c.MinutosConectado, c.PorcentajeConexion, c.NumeroReconexiones, ahora))
            {
                actualizadas++;
                if (fila.Estado != anterior)
                {
                    cambios.Add(new CambioEstadoAsistencia(c.EstudianteId, anterior, fila.Estado));
                }
            }
            else
            {
                sinCambios++;
            }
        }

        return new AplicacionCalculo([.. existentes, .. nuevas], nuevas, actualizadas, sinCambios, manuales, cambios);
    }

    /// <summary>Filas del DTO, por número de cuenta e Id del estudiante.</summary>
    private async Task<IReadOnlyList<FilaAsistencia>> FilasAsync(IReadOnlyList<AsistenciaEntidad> asistencias, ParametrosMotor parametros, CancellationToken ct)
    {
        var estudiantes = await repositorio.ObtenerEstudiantesAsync(asistencias.Select(a => a.EstudianteId).Distinct().ToList(), ct);
        return asistencias
            .Select(a =>
            {
                estudiantes.TryGetValue(a.EstudianteId, out var e);
                return new FilaAsistencia(
                    a.EstudianteId,
                    e?.NumeroCuenta ?? string.Empty,
                    e?.NombreCompleto ?? string.Empty,
                    a.Estado,
                    ComoUtc(a.PrimeraEntradaUtc),
                    ComoUtc(a.UltimaSalidaUtc),
                    a.MinutosConectado,
                    a.PorcentajeConexion,
                    a.NumeroReconexiones,
                    a.EsAjusteManual,
                    DateTime.SpecifyKind(a.CalculadoEnUtc, DateTimeKind.Utc),
                    ExplicacionAsistencia.Generar(
                        parametros,
                        new ValoresExplicacion(a.Estado, a.EsAjusteManual, a.PrimeraEntradaUtc, a.MinutosConectado, a.PorcentajeConexion)));
            })
            .OrderBy(f => f.NumeroCuenta, StringComparer.Ordinal)
            .ThenBy(f => f.EstudianteId)
            .ToList();
    }

    private async Task<Resultado<AsistenciaSesion>> LeerProcesadaAsync(int sesionId, Solicitante solicitante, CancellationToken ct)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, ct);
        if (sesion is null)
        {
            return Resultado<AsistenciaSesion>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (NoProcesada<AsistenciaSesion>(sesion) is { } noProcesada)
        {
            return noProcesada;
        }

        var parametros = Parametros(sesion)!;
        var asistencias = await repositorio.ListarAsistenciasAsync(sesionId, paraActualizar: false, ct);
        var filas = await FilasAsync(asistencias, parametros, ct);
        return Resultado<AsistenciaSesion>.Ok(new AsistenciaSesion(Resumen(sesion, parametros, filas), filas));
    }

    // ------------------------------------------------------------------ Reglas

    /// <summary>Procesar: 409 si no está <c>Finalizada</c>; 422 por el margen de eventos o por ser una sesión corta.</summary>
    private Resultado<T>? VerificarProceso<T>(SesionParaAsistencia sesion, bool confirmarSesionCorta, Solicitante solicitante)
    {
        if (sesion.Estado != EstadoSesion.Finalizada || Parametros(sesion) is null)
        {
            return TransicionNoPermitida<T>(sesion.Estado);
        }

        var disponible = DisponibleDesde(sesion);
        if (Ahora() < disponible)
        {
            return Resultado<T>.NoProcesable(
                Texto($"Todavía pueden llegar eventos de conexión: la asistencia se puede procesar a partir de {disponible:yyyy-MM-ddTHH:mm:ssZ}."),
                CodigosAsistencia.MargenEventosPendiente,
                new Dictionary<string, object?> { [CodigosAsistencia.ExtensionDisponibleDesde] = disponible });
        }

        if (EsSesionCorta(sesion))
        {
            var minimo = opcionesAsistencia.Value.DuracionMinimaMinutos;
            if (!solicitante.EsAdministrador)
            {
                return Resultado<T>.NoProcesable(
                    Texto($"La sesión duró menos de {minimo} minutos: solo un Administrador puede procesarla."),
                    CodigosAsistencia.SesionCortaRequiereAdministrador);
            }

            if (!confirmarSesionCorta)
            {
                return Resultado<T>.NoProcesable(
                    Texto($"La sesión duró menos de {minimo} minutos: confirme el proceso con 'confirmarSesionCorta': true."),
                    CodigosAsistencia.SesionCortaRequiereConfirmacion);
            }
        }

        return null;
    }

    private async Task<Resultado<FilaAsistencia>?> VerificarAjusteAsync(SesionParaAsistencia sesion, int estudianteId, EstadoAsistencia estado, CancellationToken ct)
    {
        if (NoProcesada<FilaAsistencia>(sesion) is { } noProcesada)
        {
            return noProcesada;
        }

        var actual = estudianteId > 0
            ? (await repositorio.ListarAsistenciasAsync(sesion.Id, paraActualizar: false, ct)).FirstOrDefault(a => a.EstudianteId == estudianteId)
            : null;
        if (actual is null)
        {
            return Resultado<FilaAsistencia>.NoEncontrado(MensajeAsistenciaNoEncontrada);
        }

        return actual.Estado == estado ? EstadoSinCambio(estado) : null;
    }

    private static Resultado<FilaAsistencia> EstadoSinCambio(EstadoAsistencia estado)
        => Resultado<FilaAsistencia>.NoProcesable(
            Texto($"La asistencia ya está en estado '{estado}'."),
            CodigosAsistencia.EstadoSinCambio);

    private static Resultado<T>? NoProcesada<T>(SesionParaAsistencia sesion)
        => sesion.Estado == EstadoSesion.Procesada && Parametros(sesion) is not null
            ? null
            : Resultado<T>.NoProcesable(
                Texto($"La sesión está en estado '{sesion.Estado}': la asistencia todavía no se ha procesado."),
                CodigosAsistencia.SesionNoProcesada);

    private bool EsSesionCorta(SesionParaAsistencia sesion)
        => sesion.FinRealUtc!.Value - sesion.InicioRealUtc!.Value < TimeSpan.FromMinutes(opcionesAsistencia.Value.DuracionMinimaMinutos);

    private DateTime DisponibleDesde(SesionParaAsistencia sesion)
        => sesion.FinRealUtc!.Value.AddMinutes(opcionesZoom.Value.MargenEventosTardiosMinutos);

    /// <summary>Parámetros del motor (horario real y reglas de la sesión), o <c>null</c> si falta el horario real.</summary>
    private static ParametrosMotor? Parametros(SesionParaAsistencia sesion)
        => sesion.InicioRealUtc is { } inicio && sesion.FinRealUtc is { } fin
            ? new ParametrosMotor(inicio, fin, sesion.ToleranciaMinutos, sesion.PorcentajeMinimo)
            : null;

    private static ResumenAsistencia Resumen(SesionParaAsistencia sesion, ParametrosMotor parametros, IReadOnlyList<FilaAsistencia> filas)
    {
        var t = Totales(filas);
        return new ResumenAsistencia(
            sesion.Id,
            sesion.Estado,
            MotorAsistencia.DuracionMinutos(parametros.InicioRealUtc, parametros.FinRealUtc),
            sesion.ToleranciaMinutos,
            sesion.PorcentajeMinimo,
            t.Total,
            t.Presentes,
            t.Tardes,
            t.Ausentes,
            t.Justificados,
            Porcentaje(t.Presentes + t.Tardes, t.Total),
            Porcentaje(t.Presentes + t.Tardes + t.Justificados, t.Total));
    }

    private static TotalesAsistencia Totales(IEnumerable<FilaAsistencia> filas) => Totales(filas.Select(f => f.Estado));

    private static TotalesAsistencia Totales(IEnumerable<EstadoAsistencia> estados)
    {
        var lista = estados.ToList();
        return new TotalesAsistencia(
            lista.Count,
            lista.Count(e => e == EstadoAsistencia.Presente),
            lista.Count(e => e == EstadoAsistencia.Tarde),
            lista.Count(e => e == EstadoAsistencia.Ausente),
            lista.Count(e => e == EstadoAsistencia.Justificado));
    }

    private static decimal Porcentaje(int parte, int total)
        => total == 0 ? 0m : Math.Round(parte * 100m / total, 2, MidpointRounding.AwayFromZero);

    // ------------------------------------------------------------------ Utilidades

    private static Resultado<T> TransicionNoPermitida<T>(EstadoSesion actual)
        => Resultado<T>.Conflicto(
            Texto($"La operación no está permitida para una sesión en estado '{actual}'."),
            CodigosSesion.TransicionNoPermitida,
            new Dictionary<string, object?> { [CodigosSesion.ExtensionEstadoActual] = actual.ToString() });

    /// <summary>
    /// Guarda los cambios pendientes; un rechazo de la base revierte todo (D8-1):
    /// <list type="bullet">
    /// <item>unicidad → 409 <c>OPERACION_CONCURRENTE</c> (otra petición creó la misma fila; reintentable);</item>
    /// <item>clave foránea → 409 <c>CONFLICTO_CONCURRENTE</c> (un registro referenciado cambió a la vez);</item>
    /// <item>fila a modificar inexistente → 404 con <paramref name="mensajeNoEncontrado"/>;</item>
    /// <item>CHECK → error interno (500 genérico, sin detalles): es un dato que el dominio debió rechazar o un esquema
    /// sin migrar, no un recurso inexistente.</item>
    /// </list>
    /// </summary>
    /// <exception cref="InvalidOperationException">Si la base rechaza los cambios por una restricción CHECK.</exception>
    private async Task<Resultado<T>?> GuardarAsync<T>(int sesionId, string mensajeNoEncontrado, CancellationToken ct)
    {
        var guardado = await unidadDeTrabajo.GuardarCambiosAsync(ct);
        switch (guardado)
        {
            case ResultadoGuardado.Guardado:
                return null;
            case ResultadoGuardado.Duplicado:
            case ResultadoGuardado.ClaveIdempotenciaDuplicada:
                LogGuardadoRechazado(logger, sesionId, guardado.ToString());
                return Resultado<T>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
            case ResultadoGuardado.ReferenciaInvalida:
                LogGuardadoRechazado(logger, sesionId, guardado.ToString());
                return Resultado<T>.Conflicto(MensajeConflictoConcurrente, CodigoConflictoConcurrente);
            case ResultadoGuardado.RegistroInexistente:
                LogGuardadoRechazado(logger, sesionId, guardado.ToString());
                return Resultado<T>.NoEncontrado(mensajeNoEncontrado);
            default:
                LogRestriccionDatos(logger, sesionId);
                throw new InvalidOperationException("La base de datos rechazó los cambios de asistencia por una restricción de datos.");
        }
    }

    /// <summary>Código del 409 por una clave foránea rechazada (mismo código que la Fase 5).</summary>
    public const string CodigoConflictoConcurrente = AulaCheck.Application.Integraciones.CodigosSincronizacion.ConflictoConcurrente;

    /// <summary>Mensaje del 409 <c>CONFLICTO_CONCURRENTE</c>.</summary>
    public const string MensajeConflictoConcurrente =
        "Un registro relacionado cambió mientras se guardaba la asistencia. No se guardó nada; reintente la operación.";

    /// <summary>Sin bloqueo → 409 <c>OPERACION_CONCURRENTE</c>; trabajo rechazado → su error; si no, <c>null</c>.</summary>
    private static Resultado<TSalida>? Concurrente<TValor, TSalida>(
        EjecucionExclusiva<Resultado<TValor>> ejecutada,
        out Resultado<TValor> resultado)
    {
        resultado = null!;
        if (!ejecutada.BloqueoObtenido || ejecutada.Valor is null)
        {
            return Resultado<TSalida>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        resultado = ejecutada.Valor;
        return resultado.EsCorrecto ? null : resultado.Como<TSalida>();
    }

    /// <summary>Sesión que el solicitante puede gestionar (Administrador, o el Docente de la asignatura), o <c>null</c>.</summary>
    private async Task<SesionParaAsistencia?> SesionGestionableAsync(int sesionId, Solicitante solicitante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var sesion = sesionId > 0 ? await repositorio.ObtenerSesionAsync(sesionId, ct) : null;
        if (sesion is null)
        {
            return null;
        }

        if (solicitante.EsAdministrador)
        {
            return sesion;
        }

        if (solicitante.Rol != RolUsuario.Docente)
        {
            return null;
        }

        var docente = await perfiles.ObtenerDocentePorUsuarioIdAsync(solicitante.UsuarioId, ct);
        return docente is not null && docente.Id == sesion.DocenteId ? sesion : null;
    }

    private DateTime Ahora() => timeProvider.GetUtcNow().UtcDateTime;

    private static DateTime? ComoUtc(DateTime? fecha) => fecha is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null;

    private static string Texto(FormattableString texto) => texto.ToString(CultureInfo.InvariantCulture);

    /// <summary>Resultado de aplicar el motor a las filas: todas (existentes + nuevas) y los conteos del recálculo.</summary>
    private sealed record AplicacionCalculo(
        IReadOnlyList<AsistenciaEntidad> Todas,
        IReadOnlyList<AsistenciaEntidad> Nuevas,
        int Actualizadas,
        int SinCambios,
        int ManualesConservadas,
        IReadOnlyList<CambioEstadoAsistencia> CambiosDeEstado);

    [LoggerMessage(EventId = 8001, Level = LogLevel.Information, Message = "Asistencia procesada. SesionId={SesionId}, Total={Total}, Presentes={Presentes}, Tardes={Tardes}, Ausentes={Ausentes}")]
    private static partial void LogProcesada(ILogger logger, int sesionId, int total, int presentes, int tardes, int ausentes);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Information, Message = "Asistencia recalculada. SesionId={SesionId}, Nuevas={Nuevas}, Actualizadas={Actualizadas}, SinCambios={SinCambios}, Manuales={Manuales}, CambiosDeEstado={CambiosDeEstado}")]
    private static partial void LogRecalculada(ILogger logger, int sesionId, int nuevas, int actualizadas, int sinCambios, int manuales, int cambiosDeEstado);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Information, Message = "Ajuste manual de asistencia. SesionId={SesionId}, EstudianteId={EstudianteId}, EstadoNuevo={EstadoNuevo}")]
    private static partial void LogAjuste(ILogger logger, int sesionId, int estudianteId, string estadoNuevo);

    [LoggerMessage(EventId = 8004, Level = LogLevel.Warning, Message = "La base rechazo los cambios de asistencia; no se guardo nada. SesionId={SesionId}, Resultado={Resultado}")]
    private static partial void LogGuardadoRechazado(ILogger logger, int sesionId, string resultado);

    [LoggerMessage(EventId = 8005, Level = LogLevel.Warning, Message = "La base rechazo los cambios de asistencia por una restriccion CHECK; no se guardo nada. SesionId={SesionId}")]
    private static partial void LogRestriccionDatos(ILogger logger, int sesionId);
}
