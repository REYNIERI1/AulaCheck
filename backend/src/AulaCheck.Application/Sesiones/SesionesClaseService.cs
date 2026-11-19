using System.Globalization;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Sesiones;

/// <summary>Datos de una sesión para crearla o editarla. Las fechas deben tener <c>Kind = Utc</c>.</summary>
/// <param name="Titulo">Título (hasta 150).</param>
/// <param name="InicioProgramadoUtc">Inicio programado (UTC).</param>
/// <param name="FinProgramadoUtc">Fin programado (UTC).</param>
/// <param name="ToleranciaMinutos">Tolerancia propia, o <c>null</c> para copiar la predeterminada de la asignatura.</param>
/// <param name="PorcentajeMinimo">Porcentaje propio, o <c>null</c> para copiar el predeterminado de la asignatura.</param>
public sealed record DatosSesion(
    string? Titulo,
    DateTime InicioProgramadoUtc,
    DateTime FinProgramadoUtc,
    int? ToleranciaMinutos,
    decimal? PorcentajeMinimo);

/// <summary>Datos de una programación recurrente (hora local de la zona académica).</summary>
public sealed record DatosRecurrencia(
    string? Titulo,
    DateOnly FechaInicio,
    DateOnly FechaFin,
    IReadOnlyList<string> DiasSemana,
    TimeOnly HoraInicio,
    int DuracionMinutos,
    int? ToleranciaMinutos,
    decimal? PorcentajeMinimo);

/// <summary>Resultado de una recurrencia: la serie y sus sesiones, en orden cronológico.</summary>
public sealed record SerieCreada(Guid SerieId, IReadOnlyList<SesionDetalle> Sesiones);

/// <summary>Consulta del listado de sesiones (fechas UTC sobre el inicio programado: <c>desde ≤ inicio &lt; hasta</c>).</summary>
public sealed record ConsultaSesiones(
    int NumeroPagina,
    int Tamano,
    int? AsignaturaId,
    EstadoSesion? Estado,
    DateTime? DesdeUtc,
    DateTime? HastaUtc,
    Guid? SerieId);

/// <summary>
/// Sesiones de clase (Fase 6): consultas con alcance por rol, creación individual y recurrente, edición y
/// transiciones (iniciar, finalizar, cancelar), con auditoría en la misma transacción.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>La autorización por rol (401/403) la aplica la API. Aquí, una asignatura o sesión ajena (Docente) o sin
/// matrícula activa (Estudiante) se trata como inexistente (404).</item>
/// <item>Orden: 400 → 404 → 422 → 409. Excepción deliberada: en la edición y en el inicio, un estado que no admite
/// la operación responde 409 antes de las reglas 422 que solo tienen sentido en <c>Programada</c>.</item>
/// <item>Todas las escrituras de las sesiones de un docente se serializan con el bloqueo
/// <c>AulaCheck:Sesiones:Docente:{docenteId}</c> (espera máxima de 10 s; si no se obtiene, 409
/// <c>OPERACION_CONCURRENTE</c>). Dentro del bloqueo se comprueban los conflictos de horario y la regla de una sola
/// sesión en curso.</item>
/// <item>Las fechas reales y las de auditoría las fija el servidor (<see cref="TimeProvider"/>).</item>
/// </list>
/// </remarks>
public sealed partial class SesionesClaseService(
    ISesionesClaseRepository sesiones,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IEjecucionSerializada ejecucion,
    IOptions<SesionesOptions> opciones,
    TimeProvider timeProvider,
    ILogger<SesionesClaseService> logger)
{
    /// <summary>Espera máxima del bloqueo por docente.</summary>
    public static readonly TimeSpan EsperaBloqueo = TimeSpan.FromMilliseconds(10_000);

    /// <summary>Mensaje del 404 de una sesión.</summary>
    public const string MensajeSesionNoEncontrada = "La sesión no existe.";

    /// <summary>Mensaje del 404 de una asignatura.</summary>
    public const string MensajeAsignaturaNoEncontrada = "La asignatura no existe.";

    /// <summary>Mensaje del 409 <c>OPERACION_CONCURRENTE</c>.</summary>
    public const string MensajeOperacionConcurrente =
        "Hay otra operación en curso sobre las sesiones de este docente, o la asignatura cambió de docente. Consulte las sesiones antes de reintentar.";

    /// <summary>Mensaje del 422 <c>ASIGNATURA_INACTIVA</c>.</summary>
    public const string MensajeAsignaturaInactiva = "La asignatura está inactiva.";

    /// <summary>Mensaje del 422 <c>INICIO_EN_PASADO</c>.</summary>
    public const string MensajeInicioEnPasado = "El inicio programado debe ser posterior a la hora actual del servidor.";

    /// <summary>Mensaje del 409 <c>CONFLICTO_HORARIO</c> cuando lo detecta el índice único de la base.</summary>
    public const string MensajeConflictoIndice =
        "Ya existe una sesión no cancelada de la asignatura con el mismo inicio programado. Consulte las sesiones antes de reintentar.";

    private const string MensajeZonaSinDatos = "La fecha debe incluir la zona horaria (Z o un desfase).";

    /// <summary>Nombre del recurso del bloqueo de un docente.</summary>
    public static string RecursoBloqueo(int docenteId)
        => string.Create(CultureInfo.InvariantCulture, $"AulaCheck:Sesiones:Docente:{docenteId}");

    // ------------------------------------------------------------------ Consultas

    /// <summary>
    /// Listado paginado: todas para el Administrador; las de sus asignaturas para un Docente; las de asignaturas con
    /// matrícula Activa para un Estudiante.
    /// </summary>
    public async Task<Pagina<SesionDetalle>> ListarAsync(ConsultaSesiones consulta, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var alcance = await ResolverAlcanceLecturaAsync(solicitante, cancellationToken);
        if (alcance.SinAcceso)
        {
            return Pagina<SesionDetalle>.Vacia(consulta.NumeroPagina, consulta.Tamano);
        }

        return await sesiones.ListarAsync(
            new FiltroSesiones(
                consulta.NumeroPagina,
                consulta.Tamano,
                consulta.AsignaturaId,
                consulta.Estado,
                consulta.DesdeUtc,
                consulta.HastaUtc,
                consulta.SerieId,
                alcance.DocenteId,
                alcance.EstudianteId),
            cancellationToken);
    }

    /// <summary>Detalle de una sesión visible para el solicitante (si no, 404).</summary>
    public async Task<Resultado<SesionDetalle>> ObtenerAsync(int id, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var acceso = id > 0 ? await sesiones.ObtenerAccesoAsync(id, cancellationToken) : null;
        if (acceso is null || !await PuedeLeerAsync(solicitante, acceso.AsignaturaId, acceso.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    // ------------------------------------------------------------------ Creación

    /// <summary>Crea una sesión programada en la asignatura.</summary>
    public async Task<Resultado<SesionDetalle>> CrearAsync(
        int asignaturaId,
        DatosSesion datos,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (Prevalidar<SesionDetalle>(datos) is { } invalido)
        {
            return invalido;
        }

        // 404
        var asignatura = asignaturaId > 0 ? await sesiones.ObtenerAsignaturaAsync(asignaturaId, cancellationToken) : null;
        if (asignatura is null || !await PuedeEscribirAsync(solicitante, asignatura.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeAsignaturaNoEncontrada);
        }

        // 422
        if (!asignatura.Activa)
        {
            return Resultado<SesionDetalle>.NoProcesable(MensajeAsignaturaInactiva, CodigosSesion.AsignaturaInactiva);
        }

        if (datos.InicioProgramadoUtc <= Ahora())
        {
            return Resultado<SesionDetalle>.NoProcesable(MensajeInicioEnPasado, CodigosSesion.InicioEnPasado);
        }

        // 409 (dentro del bloqueo)
        var docenteId = asignatura.DocenteId;
        var intervalo = new IntervaloUtc(datos.InicioProgramadoUtc, datos.FinProgramadoUtc);
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var creado = await CrearEnBloqueoAsync(asignaturaId, docenteId, [intervalo], datos.Titulo!, datos.ToleranciaMinutos, datos.PorcentajeMinimo, serieId: null, solicitante, ct);
                return new TrabajoExclusivo<Resultado<IReadOnlyList<int>>>(creado.EsCorrecto, creado);
            },
            cancellationToken);

        if (Concurrente<IReadOnlyList<int>, SesionDetalle>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        var id = resultado.Valor![0];
        LogSesionCreada(logger, id, asignaturaId);
        return await DetalleAsync(id, creado: true, cancellationToken);
    }

    /// <summary>
    /// Programación recurrente: crea todas las sesiones de la serie o ninguna (si alguna choca con otra existente,
    /// 409 con la lista de conflictos).
    /// </summary>
    public async Task<Resultado<SerieCreada>> CrearRecurrenciaAsync(
        int asignaturaId,
        DatosRecurrencia datos,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400: días de la semana.
        var dias = new List<DayOfWeek>();
        foreach (var nombre in datos.DiasSemana ?? [])
        {
            if (DiasSemana.Convertir(nombre) is not { } dia)
            {
                return Validacion<SerieCreada>("DiasSemana", $"Los días válidos son: {string.Join(", ", DiasSemana.Nombres)} (sin tilde).");
            }

            if (dias.Contains(dia))
            {
                return Validacion<SerieCreada>("DiasSemana", "Los días de la semana no pueden repetirse.");
            }

            dias.Add(dia);
        }

        // 400: rango, duración y número de sesiones (la generación es pura).
        var zona = ZonaHorariaAcademica.Resolver(opciones.Value.ZonaHoraria)
            ?? throw new InvalidOperationException("La zona horaria académica configurada no es válida.");
        var generacion = GeneradorRecurrencia.Generar(datos.FechaInicio, datos.FechaFin, dias, datos.HoraInicio, datos.DuracionMinutos, zona);
        switch (generacion.Error)
        {
            case ErrorRecurrencia.RangoInvertido:
                return Validacion<SerieCreada>("FechaFin", "La fecha de fin no puede ser anterior a la fecha de inicio.");
            case ErrorRecurrencia.RangoExcedido:
                return Validacion<SerieCreada>("FechaFin", $"El rango de fechas no puede superar {GeneradorRecurrencia.MaxDiasRango} días.");
            case ErrorRecurrencia.SinDias:
                return Validacion<SerieCreada>("DiasSemana", "Indique al menos un día de la semana.");
            case ErrorRecurrencia.DuracionInvalida:
                return Validacion<SerieCreada>(
                    "DuracionMinutos",
                    $"La duración debe estar entre {SesionClase.DuracionMinimaMinutos} y {SesionClase.DuracionMaximaMinutos} minutos.");
            case ErrorRecurrencia.SinSesiones:
                return Validacion<SerieCreada>("DiasSemana", "Ningún día del rango coincide con los días de la semana indicados: no se generaría ninguna sesión.");
        }

        // 400: título y parámetros, con las reglas del dominio (horario de prueba válido).
        var prueba = DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Utc);
        var minutosPrueba = Math.Clamp(datos.DuracionMinutos, SesionClase.DuracionMinimaMinutos, SesionClase.DuracionMaximaMinutos);
        if (ValidarConDominio<SerieCreada>(datos.Titulo, prueba, prueba.AddMinutes(minutosPrueba), datos.ToleranciaMinutos, datos.PorcentajeMinimo) is { } invalido)
        {
            return invalido;
        }

        // 404
        var asignatura = asignaturaId > 0 ? await sesiones.ObtenerAsignaturaAsync(asignaturaId, cancellationToken) : null;
        if (asignatura is null || !await PuedeEscribirAsync(solicitante, asignatura.DocenteId, cancellationToken))
        {
            return Resultado<SerieCreada>.NoEncontrado(MensajeAsignaturaNoEncontrada);
        }

        // 422
        switch (generacion.Error)
        {
            case ErrorRecurrencia.LimiteExcedido:
                return Resultado<SerieCreada>.NoProcesable(
                    $"La programación generaría más de {GeneradorRecurrencia.MaxSesiones} sesiones. Reduzca el rango o los días.",
                    CodigosSesion.LimiteRecurrencia);
            case ErrorRecurrencia.HoraLocalInvalida:
                return Resultado<SerieCreada>.NoProcesable(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"La hora local {datos.HoraInicio:HH\\:mm} no existe o es ambigua el {generacion.FechaInvalida:yyyy-MM-dd} en la zona horaria académica por un cambio de horario."),
                    CodigosSesion.HoraLocalInvalida);
        }

        if (!asignatura.Activa)
        {
            return Resultado<SerieCreada>.NoProcesable(MensajeAsignaturaInactiva, CodigosSesion.AsignaturaInactiva);
        }

        var intervalos = generacion.Sesiones;
        if (intervalos[0].InicioUtc <= Ahora())
        {
            return Resultado<SerieCreada>.NoProcesable(
                "Todas las sesiones generadas deben iniciar después de la hora actual del servidor; al menos una ya pasó.",
                CodigosSesion.InicioEnPasado);
        }

        // 409 (dentro del bloqueo): todo o nada.
        var docenteId = asignatura.DocenteId;
        var serieId = Guid.NewGuid();
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var creado = await CrearEnBloqueoAsync(asignaturaId, docenteId, intervalos, datos.Titulo!, datos.ToleranciaMinutos, datos.PorcentajeMinimo, serieId, solicitante, ct);
                return new TrabajoExclusivo<Resultado<IReadOnlyList<int>>>(creado.EsCorrecto, creado);
            },
            cancellationToken);

        if (Concurrente<IReadOnlyList<int>, SerieCreada>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        LogSerieCreada(logger, serieId, asignaturaId, resultado.Valor!.Count);
        var creadas = await sesiones.ListarPorSerieAsync(serieId, cancellationToken);
        return Resultado<SerieCreada>.Creado(new SerieCreada(serieId, creadas));
    }

    // ------------------------------------------------------------------ Edición

    /// <summary>
    /// Edita una sesión programada (no cambia su asignatura). Sin cambios efectivos responde 200 sin auditoría.
    /// <c>null</c> en un parámetro copia el predeterminado vigente de la asignatura.
    /// </summary>
    public async Task<Resultado<SesionDetalle>> EditarAsync(
        int id,
        DatosSesion datos,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (Prevalidar<SesionDetalle>(datos) is { } invalido)
        {
            return invalido;
        }

        // 404
        var acceso = id > 0 ? await sesiones.ObtenerAccesoAsync(id, cancellationToken) : null;
        if (acceso is null || !await PuedeEscribirAsync(solicitante, acceso.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 409 por estado antes del 422: la regla del inicio futuro solo aplica a una sesión editable.
        if (acceso.Estado != EstadoSesion.Programada)
        {
            return NoEditable<SesionDetalle>(acceso.Estado);
        }

        // 422
        if (datos.InicioProgramadoUtc <= Ahora())
        {
            return Resultado<SesionDetalle>.NoProcesable(MensajeInicioEnPasado, CodigosSesion.InicioEnPasado);
        }

        // 409 (dentro del bloqueo)
        var docenteId = acceso.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var editado = await EditarEnBloqueoAsync(id, docenteId, datos, solicitante, ct);
                return new TrabajoExclusivo<Resultado<bool>>(editado.EsCorrecto, editado);
            },
            cancellationToken);

        if (Concurrente<bool, SesionDetalle>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        if (resultado.Valor)
        {
            LogSesionEditada(logger, id);
        }
        else
        {
            LogSesionSinCambios(logger, id);
        }

        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    // ------------------------------------------------------------------ Transiciones

    /// <summary>Inicia una sesión programada (<c>Programada → EnCurso</c>). La hora real es la del servidor.</summary>
    public async Task<Resultado<SesionDetalle>> IniciarAsync(int id, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 404
        var acceso = id > 0 ? await sesiones.ObtenerAccesoAsync(id, cancellationToken) : null;
        if (acceso is null || !await PuedeEscribirAsync(solicitante, acceso.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 409 por estado antes del 422: la ventana y la asignatura activa solo aplican a una sesión programada.
        if (acceso.Estado != EstadoSesion.Programada)
        {
            return TransicionNoPermitida<SesionDetalle>(acceso.Estado);
        }

        // 422
        if (!acceso.AsignaturaActiva)
        {
            return Resultado<SesionDetalle>.NoProcesable(MensajeAsignaturaInactiva, CodigosSesion.AsignaturaInactiva);
        }

        if (VerificarVentana(acceso, Ahora()) is { } fueraDeVentana)
        {
            return fueraDeVentana;
        }

        // 409 (dentro del bloqueo)
        var docenteId = acceso.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var iniciado = await IniciarEnBloqueoAsync(id, docenteId, solicitante, ct);
                return new TrabajoExclusivo<Resultado<bool>>(iniciado.EsCorrecto, iniciado);
            },
            cancellationToken);

        if (Concurrente<bool, SesionDetalle>(ejecutada, out _) is { } rechazo)
        {
            return rechazo;
        }

        LogTransicion(logger, id, nameof(EstadoSesion.EnCurso));
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>Finaliza una sesión en curso (<c>EnCurso → Finalizada</c>). La hora real es la del servidor.</summary>
    public async Task<Resultado<SesionDetalle>> FinalizarAsync(int id, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        var acceso = id > 0 ? await sesiones.ObtenerAccesoAsync(id, cancellationToken) : null;
        if (acceso is null || !await PuedeEscribirAsync(solicitante, acceso.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var docenteId = acceso.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var finalizado = await FinalizarEnBloqueoAsync(id, docenteId, solicitante, ct);
                return new TrabajoExclusivo<Resultado<bool>>(finalizado.EsCorrecto, finalizado);
            },
            cancellationToken);

        if (Concurrente<bool, SesionDetalle>(ejecutada, out _) is { } rechazo)
        {
            return rechazo;
        }

        LogTransicion(logger, id, nameof(EstadoSesion.Finalizada));
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>
    /// Cancela una sesión programada (<c>Programada → Cancelada</c>). El motivo (opcional, hasta 500) se guarda en la
    /// auditoría. Se permite con la asignatura inactiva.
    /// </summary>
    public async Task<Resultado<SesionDetalle>> CancelarAsync(int id, string? motivo, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        var motivoNormalizado = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (motivo is not null && motivo.Length > MotivoMaxLength)
        {
            return Validacion<SesionDetalle>("Motivo", $"El motivo no puede superar {MotivoMaxLength} caracteres.");
        }

        // 404
        var acceso = id > 0 ? await sesiones.ObtenerAccesoAsync(id, cancellationToken) : null;
        if (acceso is null || !await PuedeEscribirAsync(solicitante, acceso.DocenteId, cancellationToken))
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var docenteId = acceso.DocenteId;
        var ejecutada = await ejecucion.EjecutarAsync(
            RecursoBloqueo(docenteId),
            EsperaBloqueo,
            async ct =>
            {
                var cancelado = await CancelarEnBloqueoAsync(id, docenteId, motivoNormalizado, solicitante, ct);
                return new TrabajoExclusivo<Resultado<bool>>(cancelado.EsCorrecto, cancelado);
            },
            cancellationToken);

        if (Concurrente<bool, SesionDetalle>(ejecutada, out _) is { } rechazo)
        {
            return rechazo;
        }

        LogTransicion(logger, id, nameof(EstadoSesion.Cancelada));
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>Longitud máxima del motivo de cancelación.</summary>
    public const int MotivoMaxLength = 500;

    // ------------------------------------------------------------------ Trabajo dentro del bloqueo

    private async Task<Resultado<IReadOnlyList<int>>> CrearEnBloqueoAsync(
        int asignaturaId,
        int docenteId,
        IReadOnlyList<IntervaloUtc> intervalos,
        string titulo,
        int? tolerancia,
        decimal? porcentaje,
        Guid? serieId,
        Solicitante solicitante,
        CancellationToken ct)
    {
        // Se relee dentro del bloqueo: predeterminados vigentes, estado y docente actual.
        var asignatura = await sesiones.ObtenerAsignaturaAsync(asignaturaId, ct);
        if (asignatura is null)
        {
            return Resultado<IReadOnlyList<int>>.NoEncontrado(MensajeAsignaturaNoEncontrada);
        }

        if (asignatura.DocenteId != docenteId)
        {
            // La asignatura cambió de docente mientras se esperaba el bloqueo de su docente anterior.
            return Resultado<IReadOnlyList<int>>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (!asignatura.Activa)
        {
            return Resultado<IReadOnlyList<int>>.NoProcesable(MensajeAsignaturaInactiva, CodigosSesion.AsignaturaInactiva);
        }

        var ahora = Ahora();
        if (intervalos[0].InicioUtc <= ahora)
        {
            return Resultado<IReadOnlyList<int>>.NoProcesable(MensajeInicioEnPasado, CodigosSesion.InicioEnPasado);
        }

        var existentes = await sesiones.ListarHorariosDelDocenteAsync(docenteId, intervalos[0].InicioUtc, intervalos[^1].FinUtc, null, ct);
        var conflictos = ConflictosHorario.Buscar(intervalos, existentes);
        if (!opciones.Value.PermitirHorariosSolapados && conflictos.Count > 0)
        {
            return Resultado<IReadOnlyList<int>>.Conflicto(
                ConflictosHorario.Mensaje(conflictos, incluirSolicitado: serieId is not null),
                CodigosSesion.ConflictoHorario);
        }

        var personalizados = tolerancia is not null || porcentaje is not null;
        var nuevas = new List<SesionClase>(intervalos.Count);
        try
        {
            foreach (var intervalo in intervalos)
            {
                nuevas.Add(new SesionClase(
                    asignaturaId,
                    titulo,
                    intervalo.InicioUtc,
                    intervalo.FinUtc,
                    tolerancia ?? asignatura.ToleranciaMinutosPredeterminada,
                    porcentaje ?? asignatura.PorcentajeMinimoPredeterminado,
                    personalizados,
                    serieId));
            }
        }
        catch (ArgumentException ex)
        {
            return Resultado<IReadOnlyList<int>>.Validacion(ex);
        }

        foreach (var sesion in nuevas)
        {
            sesiones.Agregar(sesion);
        }

        if (await GuardarAsync<IReadOnlyList<int>>(MensajeAsignaturaNoEncontrada, ct) is { } fallo)
        {
            return fallo;
        }

        foreach (var sesion in nuevas)
        {
            sesiones.AgregarAuditoria(new AuditoriaSesion(
                sesion.Id,
                AccionAuditoriaSesion.Creada,
                solicitante.UsuarioId,
                ahora,
                DetalleAuditoriaSesion.Creada(sesion, serieId)));
        }

        if (await GuardarAsync<IReadOnlyList<int>>(MensajeAsignaturaNoEncontrada, ct) is { } falloAuditoria)
        {
            return falloAuditoria;
        }

        return Resultado<IReadOnlyList<int>>.Ok(nuevas.Select(s => s.Id).ToList());
    }

    private async Task<Resultado<bool>> EditarEnBloqueoAsync(int id, int docenteId, DatosSesion datos, Solicitante solicitante, CancellationToken ct)
    {
        // Copia sin rastreo: los cambios en memoria de Reprogramar nunca se guardan por el change tracker.
        var sesion = await sesiones.ObtenerSinRastreoAsync(id, ct);
        if (sesion is null)
        {
            return Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.Estado != EstadoSesion.Programada)
        {
            return NoEditable<bool>(sesion.Estado);
        }

        var asignatura = await sesiones.ObtenerAsignaturaAsync(sesion.AsignaturaId, ct);
        if (asignatura is null)
        {
            return Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (asignatura.DocenteId != docenteId)
        {
            return Resultado<bool>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        var tolerancia = datos.ToleranciaMinutos ?? asignatura.ToleranciaMinutosPredeterminada;
        var porcentaje = datos.PorcentajeMinimo ?? asignatura.PorcentajeMinimoPredeterminado;
        var personalizados = datos.ToleranciaMinutos is not null || datos.PorcentajeMinimo is not null;

        IReadOnlyList<CambioSesion> cambios;
        try
        {
            cambios = sesion.Reprogramar(datos.Titulo!, datos.InicioProgramadoUtc, datos.FinProgramadoUtc, tolerancia, porcentaje, personalizados);
        }
        catch (ArgumentException ex)
        {
            return Resultado<bool>.Validacion(ex);
        }

        if (cambios.Count == 0)
        {
            // Sin cambios efectivos: 200 sin auditoría (la transacción no tiene nada que confirmar).
            return Resultado<bool>.Ok(false);
        }

        // Solo se buscan conflictos si cambió el horario: así una sesión que ya choca por una reasignación de docente
        // (limitación conocida) puede seguir editando su título o sus parámetros.
        var cambioHorario = cambios.Any(c => c.Campo is "inicioProgramadoUtc" or "finProgramadoUtc");
        if (cambioHorario)
        {
            var intervalo = new IntervaloUtc(datos.InicioProgramadoUtc, datos.FinProgramadoUtc);
            var existentes = await sesiones.ListarHorariosDelDocenteAsync(docenteId, intervalo.InicioUtc, intervalo.FinUtc, id, ct);
            var conflictos = ConflictosHorario.Buscar([intervalo], existentes);
            if (!opciones.Value.PermitirHorariosSolapados && conflictos.Count > 0)
            {
                return Resultado<bool>.Conflicto(ConflictosHorario.Mensaje(conflictos, incluirSolicitado: false), CodigosSesion.ConflictoHorario);
            }
        }

        int filas;
        try
        {
            filas = await sesiones.ActualizarProgramadaAsync(
                id,
                new ValoresSesionProgramada(
                    sesion.Titulo,
                    sesion.InicioProgramadoUtc,
                    sesion.FinProgramadoUtc,
                    sesion.ToleranciaMinutos,
                    sesion.PorcentajeMinimo,
                    sesion.ParametrosPersonalizados),
                ct);
        }
        catch (ConflictoConcurrenteException)
        {
            return Resultado<bool>.Conflicto(MensajeConflictoIndice, CodigosSesion.ConflictoHorario);
        }

        if (filas == 0)
        {
            var estado = await sesiones.ObtenerEstadoAsync(id, ct);
            return estado is { } actual ? NoEditable<bool>(actual) : Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        sesiones.AgregarAuditoria(new AuditoriaSesion(id, AccionAuditoriaSesion.Modificada, solicitante.UsuarioId, Ahora(), DetalleAuditoriaSesion.Modificada(cambios)));
        return await GuardarAsync<bool>(MensajeSesionNoEncontrada, ct) ?? Resultado<bool>.Ok(true);
    }

    private async Task<Resultado<bool>> IniciarEnBloqueoAsync(int id, int docenteId, Solicitante solicitante, CancellationToken ct)
    {
        var acceso = await sesiones.ObtenerAccesoAsync(id, ct);
        if (acceso is null)
        {
            return Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (acceso.Estado != EstadoSesion.Programada)
        {
            return TransicionNoPermitida<bool>(acceso.Estado);
        }

        if (acceso.DocenteId != docenteId)
        {
            return Resultado<bool>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (!acceso.AsignaturaActiva)
        {
            return Resultado<bool>.NoProcesable(MensajeAsignaturaInactiva, CodigosSesion.AsignaturaInactiva);
        }

        var ahora = Ahora();
        if (VerificarVentana(acceso, ahora) is { } fueraDeVentana)
        {
            return fueraDeVentana.Como<bool>();
        }

        if (await sesiones.ObtenerOtraSesionEnCursoAsync(docenteId, id, ct) is { } otra)
        {
            return Resultado<bool>.Conflicto(
                string.Create(CultureInfo.InvariantCulture, $"El docente ya tiene otra sesión en curso (sesión {otra}). Finalícela antes de iniciar esta."),
                CodigosSesion.DocenteConSesionEnCurso);
        }

        if (await sesiones.IniciarAsync(id, ahora, ct) == 0)
        {
            return await TransicionFallidaAsync(id, ct);
        }

        sesiones.AgregarAuditoria(new AuditoriaSesion(id, AccionAuditoriaSesion.Iniciada, solicitante.UsuarioId, ahora, DetalleAuditoriaSesion.Iniciada(ahora)));
        return await GuardarAsync<bool>(MensajeSesionNoEncontrada, ct) ?? Resultado<bool>.Ok(true);
    }

    private async Task<Resultado<bool>> FinalizarEnBloqueoAsync(int id, int docenteId, Solicitante solicitante, CancellationToken ct)
    {
        // Fase 7: después del bloqueo del docente se toma el de la ingesta de la sesión (orden docente → sesión; la
        // ingesta nunca toma el del docente, así que no hay ciclos). Así ningún lote se procesa con la sesión a medio
        // finalizar y las participaciones abiertas se cierran en la misma transacción.
        if (!await sesiones.PedirBloqueoAdicionalAsync(Zoom.CodigosZoom.RecursoBloqueo(id), EsperaBloqueo, ct))
        {
            return Resultado<bool>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        var acceso = await sesiones.ObtenerAccesoAsync(id, ct);
        if (acceso is null)
        {
            return Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (acceso.DocenteId != docenteId)
        {
            // La asignatura cambió de docente mientras se esperaba el bloqueo de su docente anterior.
            return Resultado<bool>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (acceso.Estado != EstadoSesion.EnCurso)
        {
            return TransicionNoPermitida<bool>(acceso.Estado);
        }

        // FinRealUtc ≥ InicioRealUtc incluso si el reloj del servidor retrocedió.
        var ahora = Ahora();
        var fin = acceso.InicioRealUtc is { } inicio && inicio > ahora ? inicio : ahora;
        if (await sesiones.FinalizarAsync(id, fin, ct) == 0)
        {
            return await TransicionFallidaAsync(id, ct);
        }

        // Fase 7 (regla 9): las participaciones abiertas se cierran en FinRealUtc, en la misma transacción.
        await sesiones.CerrarParticipacionesAbiertasAsync(id, fin, ct);

        sesiones.AgregarAuditoria(new AuditoriaSesion(id, AccionAuditoriaSesion.Finalizada, solicitante.UsuarioId, ahora, DetalleAuditoriaSesion.Finalizada(fin)));
        return await GuardarAsync<bool>(MensajeSesionNoEncontrada, ct) ?? Resultado<bool>.Ok(true);
    }

    private async Task<Resultado<bool>> CancelarEnBloqueoAsync(int id, int docenteId, string? motivo, Solicitante solicitante, CancellationToken ct)
    {
        var acceso = await sesiones.ObtenerAccesoAsync(id, ct);
        if (acceso is null)
        {
            return Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (acceso.DocenteId != docenteId)
        {
            // La asignatura cambió de docente mientras se esperaba el bloqueo de su docente anterior.
            return Resultado<bool>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
        }

        if (acceso.Estado != EstadoSesion.Programada)
        {
            return TransicionNoPermitida<bool>(acceso.Estado);
        }

        if (await sesiones.CancelarAsync(id, ct) == 0)
        {
            return await TransicionFallidaAsync(id, ct);
        }

        sesiones.AgregarAuditoria(new AuditoriaSesion(id, AccionAuditoriaSesion.Cancelada, solicitante.UsuarioId, Ahora(), DetalleAuditoriaSesion.Cancelada(motivo)));
        return await GuardarAsync<bool>(MensajeSesionNoEncontrada, ct) ?? Resultado<bool>.Ok(true);
    }

    // ------------------------------------------------------------------ Utilidades

    /// <summary>El UPDATE condicional no afectó a ninguna fila: se relee la sesión (404, o 409 con su estado).</summary>
    private async Task<Resultado<bool>> TransicionFallidaAsync(int id, CancellationToken ct)
    {
        var estado = await sesiones.ObtenerEstadoAsync(id, ct);
        return estado is { } actual
            ? TransicionNoPermitida<bool>(actual)
            : Resultado<bool>.NoEncontrado(MensajeSesionNoEncontrada);
    }

    /// <summary>Guarda los cambios pendientes; traduce los rechazos de la base (todo se revierte).</summary>
    private async Task<Resultado<T>?> GuardarAsync<T>(string mensajeNoEncontrado, CancellationToken ct)
        => await unidadDeTrabajo.GuardarCambiosAsync(ct) switch
        {
            ResultadoGuardado.Guardado => null,

            // Índice único (AsignaturaId, InicioProgramadoUtc) de las sesiones no canceladas.
            ResultadoGuardado.Duplicado => Resultado<T>.Conflicto(MensajeConflictoIndice, CodigosSesion.ConflictoHorario),

            // Clave foránea: la asignatura o la sesión se borró a la vez.
            _ => Resultado<T>.NoEncontrado(mensajeNoEncontrado),
        };

    /// <summary>
    /// Traduce el resultado de la ejecución serializada: sin bloqueo → 409 <c>OPERACION_CONCURRENTE</c>; trabajo
    /// rechazado → su error. Devuelve <c>null</c> si el trabajo se confirmó (y su resultado en <paramref name="resultado"/>).
    /// </summary>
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

    private Resultado<SesionDetalle>? VerificarVentana(SesionAcceso acceso, DateTime ahora)
    {
        var desde = acceso.InicioProgramadoUtc.AddMinutes(-opciones.Value.MinutosAnticipacionInicio);
        if (ahora >= desde && ahora <= acceso.FinProgramadoUtc)
        {
            return null;
        }

        return Resultado<SesionDetalle>.NoProcesable(
            string.Create(
                CultureInfo.InvariantCulture,
                $"La sesión solo puede iniciarse desde {opciones.Value.MinutosAnticipacionInicio} minutos antes de su inicio programado y hasta su fin programado."),
            CodigosSesion.FueraDeVentana);
    }

    private static Resultado<T> TransicionNoPermitida<T>(EstadoSesion actual)
        => Resultado<T>.Conflicto(
            $"La operación no está permitida para una sesión en estado '{actual}'.",
            CodigosSesion.TransicionNoPermitida,
            EstadoActual(actual));

    private static Resultado<T> NoEditable<T>(EstadoSesion actual)
        => Resultado<T>.Conflicto(
            $"Solo se pueden editar sesiones programadas; la sesión está en estado '{actual}'.",
            CodigosSesion.SesionNoEditable,
            EstadoActual(actual));

    private static Dictionary<string, object?> EstadoActual(EstadoSesion actual)
        => new() { [CodigosSesion.ExtensionEstadoActual] = actual.ToString() };

    private static Resultado<T> Validacion<T>(string propiedad, string mensaje)
        => Resultado<T>.Validacion(new Dictionary<string, string[]> { [propiedad] = [mensaje] });

    /// <summary>400: fechas en UTC y reglas del dominio (título, horario y parámetros), antes de comprobar el acceso.</summary>
    private static Resultado<T>? Prevalidar<T>(DatosSesion datos)
    {
        if (datos.InicioProgramadoUtc.Kind != DateTimeKind.Utc)
        {
            return Validacion<T>("InicioProgramadoUtc", MensajeZonaSinDatos);
        }

        if (datos.FinProgramadoUtc.Kind != DateTimeKind.Utc)
        {
            return Validacion<T>("FinProgramadoUtc", MensajeZonaSinDatos);
        }

        return ValidarConDominio<T>(datos.Titulo, datos.InicioProgramadoUtc, datos.FinProgramadoUtc, datos.ToleranciaMinutos, datos.PorcentajeMinimo);
    }

    /// <summary>Aplica las reglas del constructor de <see cref="SesionClase"/> sin guardar nada.</summary>
    private static Resultado<T>? ValidarConDominio<T>(string? titulo, DateTime inicio, DateTime fin, int? tolerancia, decimal? porcentaje)
    {
        try
        {
            _ = new SesionClase(
                1,
                titulo!,
                inicio,
                fin,
                tolerancia ?? SesionClase.ToleranciaPorDefecto,
                porcentaje ?? SesionClase.PorcentajeMinimoPorDefecto);
            return null;
        }
        catch (ArgumentException ex)
        {
            return Resultado<T>.Validacion(ex);
        }
    }

    private async Task<Resultado<SesionDetalle>> DetalleAsync(int id, bool creado, CancellationToken cancellationToken)
    {
        var detalle = await sesiones.ObtenerDetalleAsync(id, cancellationToken);
        if (detalle is null)
        {
            return Resultado<SesionDetalle>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        return creado ? Resultado<SesionDetalle>.Creado(detalle) : Resultado<SesionDetalle>.Ok(detalle);
    }

    private DateTime Ahora() => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Escritura: el Administrador siempre; un Docente solo sobre las asignaturas que imparte.</summary>
    private async Task<bool> PuedeEscribirAsync(Solicitante solicitante, int docenteId, CancellationToken ct)
    {
        if (solicitante.EsAdministrador)
        {
            return true;
        }

        if (solicitante.Rol != RolUsuario.Docente)
        {
            return false;
        }

        var docente = await perfiles.ObtenerDocentePorUsuarioIdAsync(solicitante.UsuarioId, ct);
        return docente is not null && docente.Id == docenteId;
    }

    /// <summary>Lectura de una sesión: Administrador; Docente de la asignatura; Estudiante con matrícula Activa.</summary>
    private async Task<bool> PuedeLeerAsync(Solicitante solicitante, int asignaturaId, int docenteId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var alcance = await ResolverAlcanceLecturaAsync(solicitante, ct);
        if (alcance.SinAcceso)
        {
            return false;
        }

        if (alcance.DocenteId is { } propio)
        {
            return propio == docenteId;
        }

        if (alcance.EstudianteId is { } estudianteId)
        {
            return await sesiones.TieneMatriculaActivaAsync(estudianteId, asignaturaId, ct);
        }

        return true;
    }

    private async Task<AlcanceSesiones> ResolverAlcanceLecturaAsync(Solicitante solicitante, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        switch (solicitante.Rol)
        {
            case RolUsuario.Administrador:
                return new AlcanceSesiones(null, null, false);
            case RolUsuario.Docente:
                var docente = await perfiles.ObtenerDocentePorUsuarioIdAsync(solicitante.UsuarioId, ct);
                return docente is null ? AlcanceSesiones.Ninguno : new AlcanceSesiones(docente.Id, null, false);
            case RolUsuario.Estudiante:
                var estudiante = await perfiles.ObtenerEstudiantePorUsuarioIdAsync(solicitante.UsuarioId, ct);
                return estudiante is null ? AlcanceSesiones.Ninguno : new AlcanceSesiones(null, estudiante.Id, false);
            default:
                return AlcanceSesiones.Ninguno;
        }
    }

    private sealed record AlcanceSesiones(int? DocenteId, int? EstudianteId, bool SinAcceso)
    {
        public static AlcanceSesiones Ninguno { get; } = new(null, null, true);
    }

    [LoggerMessage(EventId = 6001, Level = LogLevel.Information, Message = "Sesion creada. SesionId={SesionId}, AsignaturaId={AsignaturaId}")]
    private static partial void LogSesionCreada(ILogger logger, int sesionId, int asignaturaId);

    [LoggerMessage(EventId = 6002, Level = LogLevel.Information, Message = "Serie de sesiones creada. SerieId={SerieId}, AsignaturaId={AsignaturaId}, Total={Total}")]
    private static partial void LogSerieCreada(ILogger logger, Guid serieId, int asignaturaId, int total);

    [LoggerMessage(EventId = 6003, Level = LogLevel.Information, Message = "Sesion editada. SesionId={SesionId}")]
    private static partial void LogSesionEditada(ILogger logger, int sesionId);

    [LoggerMessage(EventId = 6004, Level = LogLevel.Information, Message = "Edicion de sesion sin cambios. SesionId={SesionId}")]
    private static partial void LogSesionSinCambios(ILogger logger, int sesionId);

    [LoggerMessage(EventId = 6005, Level = LogLevel.Information, Message = "Transicion de sesion. SesionId={SesionId}, Estado={Estado}")]
    private static partial void LogTransicion(ILogger logger, int sesionId, string estado);
}
