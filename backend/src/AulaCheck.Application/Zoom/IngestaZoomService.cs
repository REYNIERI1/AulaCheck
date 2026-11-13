using System.Globalization;
using System.Net.Mail;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Zoom;

/// <summary>
/// Reuniones simuladas, ingesta de eventos, vinculación manual y reproceso de participaciones (Fase 7). Hoy la
/// única fuente es un SIMULADOR (<c>ZoomSimulator</c>): no existe ninguna conexión real con Zoom.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>La autorización por rol (401/403) la aplica la API. Aquí, una sesión de otro docente se trata como
/// inexistente (404).</item>
/// <item>Orden: 400 → 404 → 422 → 409. Las comprobaciones previas se repiten dentro del bloqueo, con datos
/// releídos.</item>
/// <item>Toda escritura (crear reunión, ingesta, vinculación y reproceso) se hace en <b>una</b> transacción con el
/// bloqueo <c>AulaCheck:Zoom:Sesion:{id}</c> (10 s; si no se obtiene, 409 <c>OPERACION_CONCURRENTE</c>). La
/// finalización de la sesión (Fase 6) toma el mismo bloqueo después del de su docente.</item>
/// <item>Las participaciones son función de los eventos aceptados, los vínculos, las matrículas activas y los horarios
/// reales: se recalculan solo los estudiantes afectados y se concilian (las filas idénticas no se tocan).</item>
/// <item>Los logs solo registran identificadores y conteos: nunca correos, nombres ni cuerpos.</item>
/// </list>
/// </remarks>
public sealed partial class IngestaZoomService(
    IIngestaZoomRepository repositorio,
    ISesionesClaseRepository sesiones,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IEjecucionSerializada ejecucion,
    IMeetingEventSource fuente,
    IOptions<SesionesOptions> opcionesSesiones,
    IOptions<ZoomOptions> opcionesZoom,
    TimeProvider timeProvider,
    ILogger<IngestaZoomService> logger)
{
    /// <summary>Espera máxima del bloqueo de la sesión.</summary>
    public static readonly TimeSpan EsperaBloqueo = TimeSpan.FromMilliseconds(10_000);

    /// <summary>Mensaje del 404 de una sesión.</summary>
    public const string MensajeSesionNoEncontrada = "La sesión no existe.";

    /// <summary>Mensaje del 404 de la reunión.</summary>
    public const string MensajeReunionNoEncontrada = "La sesión no tiene una reunión virtual registrada.";

    /// <summary>Mensaje del 404 de la reunión del lote.</summary>
    public const string MensajeReunionExternaNoEncontrada = "No existe una reunión con ese proveedor e identificador.";

    /// <summary>Mensaje del 404 de un escenario.</summary>
    public const string MensajeEscenarioNoEncontrado = "El escenario no existe.";

    /// <summary>Mensaje del 404 de un participante.</summary>
    public const string MensajeParticipanteNoEncontrado = "El participante no existe en la reunión de la sesión.";

    /// <summary>Mensaje del 409 <c>OPERACION_CONCURRENTE</c>.</summary>
    public const string MensajeOperacionConcurrente =
        "Hay otra operación en curso sobre la reunión de esta sesión. Reintente en unos segundos.";

    /// <summary>Mensaje del 409 <c>CONFLICTO_IDEMPOTENCIA</c> (no invita a reintentar: el resultado sería el mismo).</summary>
    public const string MensajeConflictoIdempotencia =
        "Uno o más eventos tienen una clave de idempotencia que ya pertenece a otra reunión. El lote no se guardó; " +
        "repetirlo no cambiará el resultado. Revise los identificadores de la reunión y de los participantes.";

    private const string PrefijoIdGenerado = "SIM-ZOOM-S";

    // ------------------------------------------------------------------ Reunión

    /// <summary>
    /// Registra la reunión simulada de la sesión (solo en <c>Programada</c> o <c>EnCurso</c>). Si no se indica el
    /// identificador externo, se genera <c>SIM-ZOOM-S{sesionId}-{8 hex}</c>.
    /// </summary>
    public async Task<Resultado<ReunionResumen>> CrearReunionAsync(int sesionId, string? idReunionExterna, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (idReunionExterna is not null && !CodigosZoom.IdExternoValido(idReunionExterna))
        {
            return Validacion<ReunionResumen>("IdReunionExterna", MensajeIdExternoInvalido("identificador de la reunión"));
        }

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ReunionResumen>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 422
        if (sesion.Estado is not (EstadoSesion.Programada or EstadoSesion.EnCurso))
        {
            return SesionNoActiva<ReunionResumen>(sesion.Estado, "solo se puede registrar la reunión de una sesión programada o en curso");
        }

        var proveedor = fuente.Proveedor;
        var idExterno = idReunionExterna ?? GenerarIdReunion(sesionId);
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var creada = await CrearReunionEnBloqueoAsync(sesionId, proveedor, idExterno, ct);
                return new TrabajoExclusivo<Resultado<int>>(creada.EsCorrecto, creada);
            },
            cancellationToken);

        if (Concurrente<int, ReunionResumen>(ejecutada, out _) is { } rechazo)
        {
            return rechazo;
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<ReunionResumen>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        LogReunionCreada(logger, sesionId, reunion.Id);
        return Resultado<ReunionResumen>.Creado(reunion);
    }

    /// <summary>Reunión de la sesión (404 si la sesión no es accesible o no tiene reunión).</summary>
    public async Task<Resultado<ReunionResumen>> ObtenerReunionAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ReunionResumen>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        return reunion is null
            ? Resultado<ReunionResumen>.NoEncontrado(MensajeReunionNoEncontrada)
            : Resultado<ReunionResumen>.Ok(reunion);
    }

    /// <summary>Escenarios del simulador.</summary>
    /// <exception cref="ProveedorReunionException">Si el simulador no puede leer sus datos (500 genérico).</exception>
    public IReadOnlyList<EscenarioReunion> ListarEscenarios() => fuente.ListarEscenarios();

    // ------------------------------------------------------------------ Simulador

    /// <summary>Genera los eventos de un escenario del simulador para la reunión de la sesión y los ingiere.</summary>
    /// <exception cref="ProveedorReunionException">Si el simulador falla al leer sus datos (500 genérico).</exception>
    public async Task<Resultado<ResultadoIngesta>> EjecutarEscenarioAsync(
        int sesionId,
        string nombre,
        ModoTiempo modo,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (!Enum.IsDefined(modo))
        {
            return Validacion<ResultadoIngesta>("Modo", "El modo debe ser 'Escalado' o 'Real'.");
        }

        // 404: sesión, reunión y escenario.
        var previo = await PrepararSimuladorAsync(sesionId, solicitante, cancellationToken);
        if (!previo.EsCorrecto)
        {
            return previo.Como<ResultadoIngesta>();
        }

        if (!fuente.ListarEscenarios().Any(e => string.Equals(e.Nombre, nombre, StringComparison.Ordinal)))
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeEscenarioNoEncontrado);
        }

        var (sesion, reunion) = previo.Valor!;

        // 422
        if (VerificarEstadoIngesta(sesion) is { } noActiva)
        {
            return noActiva;
        }

        var contexto = await ContextoAsync(sesion, reunion, modo, cancellationToken);
        LoteEventosReunion lote;
        try
        {
            lote = fuente.ObtenerEscenario(nombre, contexto);
        }
        catch (ProveedorReunionException ex) when (TraducirErrorProveedor<ResultadoIngesta>(ex) is { } traducido)
        {
            return traducido;
        }

        return await IngerirLoteDelSimuladorAsync(sesion, reunion, lote, cancellationToken);
    }

    /// <summary>Genera eventos aleatorios reproducibles para la reunión de la sesión y los ingiere.</summary>
    /// <exception cref="ProveedorReunionException">Si el simulador falla al leer sus datos (500 genérico).</exception>
    public async Task<Resultado<ResultadoIngesta>> EjecutarAleatorioAsync(
        int sesionId,
        SolicitudAleatoria solicitud,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (!Enum.IsDefined(solicitud.Modo))
        {
            return Validacion<ResultadoIngesta>("Modo", "El modo debe ser 'Escalado' o 'Real'.");
        }

        // 404
        var previo = await PrepararSimuladorAsync(sesionId, solicitante, cancellationToken);
        if (!previo.EsCorrecto)
        {
            return previo.Como<ResultadoIngesta>();
        }

        var (sesion, reunion) = previo.Valor!;

        // 422
        if (VerificarEstadoIngesta(sesion) is { } noActiva)
        {
            return noActiva;
        }

        var contexto = await ContextoAsync(sesion, reunion, solicitud.Modo, cancellationToken);
        LoteEventosReunion lote;
        try
        {
            lote = fuente.GenerarAleatorio(
                new ParametrosGeneracion(solicitud.Semilla, solicitud.Participantes, solicitud.PorcentajeNoIdentificados, solicitud.ReconexionesMaximas),
                contexto);
        }
        catch (ProveedorReunionException ex) when (TraducirErrorProveedor<ResultadoIngesta>(ex) is { } traducido)
        {
            return traducido;
        }

        return await IngerirLoteDelSimuladorAsync(sesion, reunion, lote, cancellationToken);
    }

    // ------------------------------------------------------------------ Ingesta genérica

    /// <summary>
    /// Ingesta genérica de un lote normalizado (solo Administrador; la API lo exige). La reunión se busca por proveedor
    /// e identificador externo.
    /// </summary>
    public async Task<Resultado<ResultadoIngesta>> IngerirAsync(LoteEventosReunion lote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lote);

        // 400
        if (ValidarLote(lote, exigirEventos: true) is { } invalido)
        {
            return invalido;
        }

        // 404
        var reunion = await repositorio.ObtenerReunionPorIdExternoAsync(lote.Proveedor.Trim(), lote.IdReunionExterna, cancellationToken);
        if (reunion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionExternaNoEncontrada);
        }

        var sesion = await repositorio.ObtenerSesionAsync(reunion.SesionId, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        // 422
        if (VerificarEstadoIngesta(sesion) is { } noActiva)
        {
            return noActiva;
        }

        // 409
        return await IngerirConBloqueoAsync(sesion.Id, reunion.Id, Normalizar(lote), lote.Eventos.Count, 0, cancellationToken);
    }

    // ------------------------------------------------------------------ Vinculación y reproceso

    /// <summary>
    /// Vincula a mano un participante no identificado con un estudiante activo y matriculado (Activa) en la asignatura,
    /// reconstruye sus intervalos y lo audita (<c>ParticipanteVinculado</c>), todo en una transacción.
    /// </summary>
    public async Task<Resultado<ResultadoIngesta>> VincularAsync(
        int sesionId,
        string idParticipante,
        int estudianteId,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 400
        if (!CodigosZoom.IdExternoValido(idParticipante))
        {
            return Validacion<ResultadoIngesta>("IdParticipante", MensajeIdExternoInvalido("identificador del participante"));
        }

        if (estudianteId <= 0)
        {
            return Validacion<ResultadoIngesta>("EstudianteId", "El estudiante debe ser un identificador mayor que cero.");
        }

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        // 422
        if (VerificarEstadoCorreccion(sesion) is { } noActiva)
        {
            return noActiva;
        }

        // El resto de las comprobaciones (participante 404, estudiante 422, ya identificado 409) se hace en el bloqueo.
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var vinculado = await VincularEnBloqueoAsync(sesionId, reunion.Id, idParticipante, estudianteId, solicitante.UsuarioId, ct);
                return new TrabajoExclusivo<Resultado<ResultadoIngesta>>(vinculado.EsCorrecto, vinculado);
            },
            cancellationToken);

        if (Concurrente<ResultadoIngesta, ResultadoIngesta>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        LogParticipanteVinculado(logger, sesionId, reunion.Id, estudianteId);
        return resultado;
    }

    /// <summary>
    /// Reprocesa las participaciones de la sesión a partir de sus eventos aceptados, vínculos, matrículas activas y
    /// horarios reales. Es idempotente: repetirlo no cambia nada.
    /// </summary>
    public async Task<Resultado<ResultadoIngesta>> ReprocesarAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);

        // 404
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        // 422
        if (VerificarEstadoCorreccion(sesion) is { } noActiva)
        {
            return noActiva;
        }

        // 409
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var reprocesado = await ReprocesarEnBloqueoAsync(sesionId, reunion.Id, ct);
                return new TrabajoExclusivo<Resultado<ResultadoIngesta>>(reprocesado.EsCorrecto, reprocesado);
            },
            cancellationToken);

        if (Concurrente<ResultadoIngesta, ResultadoIngesta>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        var r = resultado.Valor!;
        LogReproceso(logger, sesionId, reunion.Id, r.Participaciones.Creadas, r.Participaciones.Actualizadas, r.Participaciones.Eliminadas);
        return resultado;
    }

    // ------------------------------------------------------------------ Consultas

    /// <summary>Participaciones de la sesión por estudiante (orden por número de cuenta).</summary>
    public async Task<Resultado<IReadOnlyList<ParticipacionEstudiante>>> ListarParticipacionesAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<IReadOnlyList<ParticipacionEstudiante>>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var ahora = Ahora();
        var filas = await repositorio.ListarParticipacionesAsync(sesionId, cancellationToken);
        var lista = filas
            .GroupBy(f => f.EstudianteId)
            .Select(g =>
            {
                var primero = g.First();
                var intervalos = g.OrderBy(f => f.EntradaUtc).ThenBy(f => f.Id)
                    .Select(f => new IntervaloLectura(f.Id, f.EntradaUtc, f.SalidaUtc))
                    .ToList();
                var minutos = intervalos.Sum(i => Math.Max(0, ((i.SalidaUtc ?? ahora) - i.EntradaUtc).TotalMinutes));
                return new ParticipacionEstudiante(
                    g.Key,
                    primero.NumeroCuenta,
                    primero.NombreCompleto,
                    intervalos,
                    Math.Max(0, intervalos.Count - 1),
                    Math.Round((decimal)minutos, 2, MidpointRounding.AwayFromZero));
            })
            .OrderBy(p => p.NumeroCuenta, StringComparer.Ordinal)
            .ThenBy(p => p.EstudianteId)
            .ToList();
        return Resultado<IReadOnlyList<ParticipacionEstudiante>>.Ok(lista);
    }

    /// <summary>
    /// Participantes de la reunión sin identificar (ningún evento con estudiante y sin vínculo manual), por su primer
    /// evento. Lista vacía si la sesión no tiene reunión.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<ParticipanteNoIdentificado>>> ListarNoIdentificadosAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<IReadOnlyList<ParticipanteNoIdentificado>>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<IReadOnlyList<ParticipanteNoIdentificado>>.Ok([]);
        }

        var eventos = await repositorio.ListarEventosAsync(reunion.Id, cancellationToken);
        var vinculos = await repositorio.ObtenerVinculosAsync(reunion.Id, cancellationToken);
        var lista = eventos
            .GroupBy(e => e.IdParticipanteExterno, StringComparer.Ordinal)
            .Where(g => !vinculos.ContainsKey(g.Key) && g.All(e => e.EstudianteId is null))
            .Select(g =>
            {
                var ordenados = g.OrderBy(e => e.OcurridoEnUtc).ThenBy(e => e.Id).ToList();
                return new ParticipanteNoIdentificado(
                    g.Key,
                    ordenados[0].NombreMostrado,
                    ordenados.FirstOrDefault(e => e.Email is not null)?.Email,
                    ordenados.Count,
                    ordenados[0].OcurridoEnUtc);
            })
            .OrderBy(p => p.PrimerEventoUtc)
            .ThenBy(p => p.IdParticipanteExterno, StringComparer.Ordinal)
            .ToList();
        return Resultado<IReadOnlyList<ParticipanteNoIdentificado>>.Ok(lista);
    }

    /// <summary>Todos los eventos de la reunión (incluidos los rechazados), en orden cronológico.</summary>
    public async Task<Resultado<IReadOnlyList<EventoLectura>>> LineaTiempoAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<IReadOnlyList<EventoLectura>>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<IReadOnlyList<EventoLectura>>.Ok([]);
        }

        return Resultado<IReadOnlyList<EventoLectura>>.Ok(await repositorio.ListarEventosAsync(reunion.Id, cancellationToken));
    }

    // ------------------------------------------------------------------ Trabajo dentro del bloqueo

    private async Task<Resultado<int>> CrearReunionEnBloqueoAsync(int sesionId, string proveedor, string idExterno, CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<int>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.Estado is not (EstadoSesion.Programada or EstadoSesion.EnCurso))
        {
            return SesionNoActiva<int>(sesion.Estado, "solo se puede registrar la reunión de una sesión programada o en curso");
        }

        if (await repositorio.ObtenerReunionDeSesionAsync(sesionId, ct) is not null)
        {
            return Resultado<int>.Conflicto("La sesión ya tiene una reunión virtual registrada.", CodigosZoom.ReunionExistente);
        }

        if (await repositorio.ObtenerReunionPorIdExternoAsync(proveedor, idExterno, ct) is not null)
        {
            return Resultado<int>.Conflicto("El identificador externo ya está en uso por otra reunión.", CodigosZoom.ReunionExistente);
        }

        repositorio.AgregarReunion(new ReunionVirtual(sesionId, proveedor, idExterno, Ahora()));
        return await unidadDeTrabajo.GuardarCambiosAsync(ct) switch
        {
            ResultadoGuardado.Guardado => Resultado<int>.Ok(sesionId),
            ResultadoGuardado.Duplicado => Resultado<int>.Conflicto("La sesión ya tiene una reunión virtual registrada.", CodigosZoom.ReunionExistente),
            _ => Resultado<int>.NoEncontrado(MensajeSesionNoEncontrada),
        };
    }

    private async Task<Resultado<ResultadoIngesta>> IngerirEnBloqueoAsync(
        int sesionId,
        int reunionId,
        IReadOnlyList<EventoNormalizado> lote,
        int recibidos,
        int omitidos,
        CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, ct);
        if (reunion is null || reunion.Id != reunionId)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        // Regla 2 (con los datos releídos en el bloqueo).
        var ahora = Ahora();
        var ventana = new SesionVentana(sesion.Estado, sesion.InicioRealUtc, sesion.FinRealUtc);
        var opciones = OpcionesVentana();
        var evaluacion = ClasificadorVentana.EvaluarLote(ventana, ahora, opciones);
        if (evaluacion.Admision == AdmisionLote.SesionNoActiva)
        {
            return SesionNoActiva<ResultadoIngesta>(sesion.Estado, "no admite eventos");
        }

        // Reglas 3 a 5: duplicados (guardados o repetidos en el lote), ventana de cada evento y trazabilidad.
        var eventos = await repositorio.ListarEventosParaActualizarAsync(reunion.Id, ct);
        var claves = new HashSet<string>(eventos.Select(e => e.ClaveIdempotencia), StringComparer.Ordinal);
        var nuevos = new List<EventoParticipante>();
        var duplicados = 0;
        foreach (var e in lote)
        {
            var clave = ClaveIdempotenciaZoom.Crear(reunion.Proveedor, reunion.IdReunionExterna, e.IdParticipante, e.Tipo, e.OcurridoEnUtc);
            if (!claves.Add(clave))
            {
                duplicados++;
                continue;
            }

            var evento = new EventoParticipante(reunion.Id, e.IdParticipante, e.NombreMostrado, e.Email, e.Tipo, e.OcurridoEnUtc, ahora, clave);
            var clasificacion = ClasificadorVentana.Clasificar(evaluacion, ventana, e.Tipo, e.OcurridoEnUtc, ahora, opciones);
            if (clasificacion.MotivoRechazo is { } motivo)
            {
                evento.Rechazar(motivo);
            }

            evento.MarcarProcesado(ahora);
            nuevos.Add(evento);
        }

        // Regla 11: límite de eventos guardados por reunión.
        if (eventos.Count + nuevos.Count > CodigosZoom.MaxEventosPorReunion)
        {
            return Resultado<ResultadoIngesta>.NoProcesable(
                string.Create(CultureInfo.InvariantCulture, $"La reunión superaría el máximo de {CodigosZoom.MaxEventosPorReunion} eventos guardados."),
                CodigosZoom.LimiteEventos);
        }

        foreach (var evento in nuevos)
        {
            repositorio.AgregarEvento(evento);
        }

        eventos.AddRange(nuevos);
        var vinculos = await repositorio.ObtenerVinculosAsync(reunion.Id, ct);
        var matriculados = await repositorio.ListarMatriculadosActivosAsync(sesion.AsignaturaId, ct);
        var aResolver = nuevos.Select(e => e.IdParticipanteExterno).Distinct(StringComparer.Ordinal).ToList();

        ResumenParticipaciones resumen;
        if (evaluacion.Admision == AdmisionLote.RechazoGeneral)
        {
            // Rechazo general (EVENTO_TARDIO / ASISTENCIA_PROCESADA): los eventos se guardan solo por trazabilidad,
            // con el estudiante identificado, pero las participaciones y los demás eventos no se modifican.
            var identificador = new Identificador(vinculos, matriculados);
            var porParticipante = AgruparPorParticipante(eventos);
            foreach (var id in aResolver)
            {
                var estudiante = identificador.Resolver(id, porParticipante[id]);
                foreach (var evento in nuevos.Where(n => n.IdParticipanteExterno == id))
                {
                    Identificar(evento, estudiante);
                }
            }

            resumen = ResumenParticipaciones.Vacio;
        }
        else
        {
            resumen = await RecalcularAsync(sesion, eventos, aResolver, vinculos, matriculados, [], ct);
        }

        if (await GuardarAsync<ResultadoIngesta>(sesionId, ct) is { } fallo)
        {
            return fallo;
        }

        var aceptados = nuevos.Count(e => e.Resultado == ResultadoEvento.Aceptado);
        return Resultado<ResultadoIngesta>.Ok(new ResultadoIngesta(
            sesionId,
            reunion.Id,
            recibidos,
            nuevos.Count,
            duplicados,
            aceptados,
            nuevos.Count - aceptados,
            Anomalias(nuevos),
            resumen,
            ContarNoIdentificados(eventos, vinculos),
            omitidos));
    }

    private async Task<Resultado<ResultadoIngesta>> VincularEnBloqueoAsync(
        int sesionId,
        int reunionId,
        string idParticipante,
        int estudianteId,
        int usuarioId,
        CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, ct);
        if (reunion is null || reunion.Id != reunionId)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        // 404
        var eventos = await repositorio.ListarEventosParaActualizarAsync(reunion.Id, ct);
        var delParticipante = eventos.Where(e => e.IdParticipanteExterno == idParticipante).ToList();
        if (delParticipante.Count == 0)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeParticipanteNoEncontrado);
        }

        // 422
        if (VerificarEstadoCorreccion(sesion) is { } noActiva)
        {
            return noActiva;
        }

        var matriculados = await repositorio.ListarMatriculadosActivosAsync(sesion.AsignaturaId, ct);
        if (!matriculados.Any(m => m.Id == estudianteId))
        {
            return Resultado<ResultadoIngesta>.NoProcesable(
                "El estudiante no existe, está inactivo o no tiene matrícula activa en la asignatura de la sesión.",
                CodigosZoom.EstudianteNoMatriculado);
        }

        // 409
        var vinculos = await repositorio.ObtenerVinculosAsync(reunion.Id, ct);
        if (vinculos.ContainsKey(idParticipante) || delParticipante.Any(e => e.EstudianteId is not null))
        {
            return Resultado<ResultadoIngesta>.Conflicto("El participante ya está identificado.", CodigosZoom.ParticipanteYaIdentificado);
        }

        var ahora = Ahora();
        repositorio.AgregarVinculo(new VinculoParticipante(reunion.Id, idParticipante, estudianteId, usuarioId, ahora));
        var conVinculo = new Dictionary<string, int>(vinculos, StringComparer.Ordinal) { [idParticipante] = estudianteId };
        var resumen = await RecalcularAsync(sesion, eventos, [idParticipante], conVinculo, matriculados, [], ct);

        sesiones.AgregarAuditoria(new AuditoriaSesion(
            sesionId,
            AccionAuditoriaSesion.ParticipanteVinculado,
            usuarioId,
            ahora,
            DetalleAuditoriaSesion.ParticipanteVinculado(reunion.Id, idParticipante, estudianteId, delParticipante.Count)));

        if (await GuardarAsync<ResultadoIngesta>(sesionId, ct) is { } fallo)
        {
            return fallo;
        }

        return Resultado<ResultadoIngesta>.Ok(new ResultadoIngesta(
            sesionId, reunion.Id, 0, 0, 0, 0, 0, Anomalias(delParticipante), resumen, ContarNoIdentificados(eventos, conVinculo), 0));
    }

    private async Task<Resultado<ResultadoIngesta>> ReprocesarEnBloqueoAsync(int sesionId, int reunionId, CancellationToken ct)
    {
        var sesion = await repositorio.ObtenerSesionAsync(sesionId, ct);
        if (sesion is null)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, ct);
        if (reunion is null || reunion.Id != reunionId)
        {
            return Resultado<ResultadoIngesta>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        if (VerificarEstadoCorreccion(sesion) is { } noActiva)
        {
            return noActiva;
        }

        var eventos = await repositorio.ListarEventosParaActualizarAsync(reunion.Id, ct);
        var vinculos = await repositorio.ObtenerVinculosAsync(reunion.Id, ct);
        var matriculados = await repositorio.ListarMatriculadosActivosAsync(sesion.AsignaturaId, ct);
        var todos = eventos.Select(e => e.IdParticipanteExterno).Distinct(StringComparer.Ordinal).ToList();

        // Los estudiantes con participaciones guardadas también son afectados: así se eliminan las que ya no
        // corresponden a ningún evento (p. ej. tras perder la matrícula activa).
        var conParticipaciones = (await repositorio.ListarParticipacionesParaActualizarAsync(sesionId, ct))
            .Select(p => p.EstudianteId)
            .Distinct()
            .ToList();
        var resumen = await RecalcularAsync(sesion, eventos, todos, vinculos, matriculados, conParticipaciones, ct);

        var ahora = Ahora();
        foreach (var evento in eventos.Where(e => e.ProcesadoEnUtc is null))
        {
            evento.MarcarProcesado(ahora);
        }

        if (await GuardarAsync<ResultadoIngesta>(sesionId, ct) is { } fallo)
        {
            return fallo;
        }

        return Resultado<ResultadoIngesta>.Ok(new ResultadoIngesta(
            sesionId, reunion.Id, 0, 0, 0, 0, 0, Anomalias(eventos), resumen, ContarNoIdentificados(eventos, vinculos), 0));
    }

    /// <summary>
    /// Reglas 6 a 8: resuelve la identidad de los participantes indicados, reconstruye los intervalos de los
    /// estudiantes afectados (los de antes y los de después de resolver, más <paramref name="afectadosAdicionales"/>),
    /// recalcula las anomalías de sus eventos aceptados y concilia sus participaciones. Deja los cambios pendientes en
    /// el rastreador; no guarda.
    /// </summary>
    private async Task<ResumenParticipaciones> RecalcularAsync(
        SesionParaZoom sesion,
        List<EventoParticipante> eventos,
        IReadOnlyCollection<string> aResolver,
        IReadOnlyDictionary<string, int> vinculos,
        IReadOnlyList<EstudianteMatriculado> matriculados,
        IEnumerable<int> afectadosAdicionales,
        CancellationToken ct)
    {
        var porParticipante = AgruparPorParticipante(eventos);
        var identificador = new Identificador(vinculos, matriculados);
        var afectados = new HashSet<int>(afectadosAdicionales);

        // Regla 6: identidad de los participantes de la operación (los demás conservan la guardada).
        foreach (var id in aResolver)
        {
            var delParticipante = porParticipante[id];
            var estudiante = identificador.Resolver(id, delParticipante);
            foreach (var evento in delParticipante)
            {
                if (evento.EstudianteId is { } anterior)
                {
                    afectados.Add(anterior);
                }

                Identificar(evento, estudiante);
            }

            if (estudiante is { } nuevo)
            {
                afectados.Add(nuevo);
            }
        }

        // Regla 7: participantes a reconstruir (los de la operación, para sus anomalías, y todos los de los
        // estudiantes afectados, porque sus intervalos se unen).
        var resolverSet = new HashSet<string>(aResolver, StringComparer.Ordinal);
        var entrada = new List<ParticipanteParaIntervalos>();
        foreach (var (id, delParticipante) in porParticipante)
        {
            var estudiante = delParticipante.Select(e => e.EstudianteId).FirstOrDefault(e => e is not null);
            if (!resolverSet.Contains(id) && (estudiante is null || !afectados.Contains(estudiante.Value)))
            {
                continue;
            }

            entrada.Add(new ParticipanteParaIntervalos(
                id,
                estudiante,
                delParticipante
                    .Where(e => e.Resultado == ResultadoEvento.Aceptado)
                    .Select(e => new EventoParaIntervalo(e.ClaveIdempotencia, e.TipoEvento, e.OcurridoEnUtc))
                    .ToList()));
        }

        var construccion = ConstructorIntervalos.Construir(
            entrada,
            new SesionIntervalos(sesion.Estado, sesion.InicioRealUtc!.Value, sesion.FinRealUtc));

        // Las anomalías de los aceptados se recalculan; las de rechazo no cambian.
        foreach (var evento in eventos.Where(e => e.Resultado == ResultadoEvento.Aceptado))
        {
            if (construccion.AnomaliasPorEvento.TryGetValue(evento.ClaveIdempotencia, out var anomalia) && evento.Anomalia != anomalia)
            {
                evento.MarcarAnomalia(anomalia);
            }
        }

        // Regla 8: conciliación solo de los estudiantes afectados.
        var deseadas = construccion.IntervalosPorEstudiante
            .Where(par => afectados.Contains(par.Key))
            .ToDictionary(par => par.Key, par => par.Value);
        var guardadas = await repositorio.ListarParticipacionesParaActualizarAsync(sesion.Id, ct);
        var plan = ConciliadorParticipaciones.Conciliar(
            guardadas.Select(p => new ParticipacionExistente(p.Id, p.EstudianteId, p.EntradaUtc, p.SalidaUtc)),
            deseadas,
            afectados);

        var porId = guardadas.ToDictionary(p => p.Id);
        foreach (var nueva in plan.Insertar)
        {
            repositorio.AgregarParticipacion(new Participacion(sesion.Id, nueva.EstudianteId, nueva.EntradaUtc, nueva.SalidaUtc));
        }

        foreach (var cambio in plan.Actualizar)
        {
            porId[cambio.Id].ActualizarSalida(cambio.SalidaNuevaUtc);
        }

        foreach (var id in plan.Eliminar)
        {
            repositorio.EliminarParticipacion(porId[id]);
        }

        return new ResumenParticipaciones(plan.Insertar.Count, plan.Actualizar.Count, plan.Eliminar.Count, plan.SinCambios.Count);
    }

    // ------------------------------------------------------------------ Utilidades

    private async Task<Resultado<ResultadoIngesta>> IngerirLoteDelSimuladorAsync(
        SesionParaZoom sesion,
        ReunionResumen reunion,
        LoteEventosReunion lote,
        CancellationToken cancellationToken)
    {
        // Regla 1: el lote debe corresponder a la reunión de la sesión.
        if (!string.Equals(lote.Proveedor, reunion.Proveedor, StringComparison.Ordinal)
            || !string.Equals(lote.IdReunionExterna, reunion.IdReunionExterna, StringComparison.Ordinal))
        {
            return Resultado<ResultadoIngesta>.NoProcesable("El lote no corresponde a la reunión de la sesión.", CodigosZoom.ReunionNoCorresponde);
        }

        // Un lote del simulador que no cumple las reglas del contrato es un error del proveedor (500 genérico).
        if (ValidarLote(lote, exigirEventos: false) is not null)
        {
            throw new ProveedorReunionException(ProveedorReunionException.FormatoInvalido, "El simulador generó eventos que no cumplen el formato de la ingesta.");
        }

        return await IngerirConBloqueoAsync(sesion.Id, reunion.Id, Normalizar(lote), lote.Eventos.Count, lote.ParticipantesOmitidos, cancellationToken);
    }

    private async Task<Resultado<ResultadoIngesta>> IngerirConBloqueoAsync(
        int sesionId,
        int reunionId,
        IReadOnlyList<EventoNormalizado> eventos,
        int recibidos,
        int omitidos,
        CancellationToken cancellationToken)
    {
        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var ingerido = await IngerirEnBloqueoAsync(sesionId, reunionId, eventos, recibidos, omitidos, ct);
                return new TrabajoExclusivo<Resultado<ResultadoIngesta>>(ingerido.EsCorrecto, ingerido);
            },
            cancellationToken);

        if (Concurrente<ResultadoIngesta, ResultadoIngesta>(ejecutada, out var resultado) is { } rechazo)
        {
            return rechazo;
        }

        var r = resultado.Valor!;
        LogIngesta(logger, sesionId, reunionId, r.Recibidos, r.Nuevos, r.Duplicados, r.Aceptados, r.Rechazados);
        return resultado;
    }

    private async Task<Resultado<(SesionParaZoom Sesion, ReunionResumen Reunion)>> PrepararSimuladorAsync(int sesionId, Solicitante solicitante, CancellationToken ct)
    {
        var sesion = await SesionGestionableAsync(sesionId, solicitante, ct);
        if (sesion is null)
        {
            return Resultado<(SesionParaZoom, ReunionResumen)>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, ct);
        return reunion is null
            ? Resultado<(SesionParaZoom, ReunionResumen)>.NoEncontrado(MensajeReunionNoEncontrada)
            : Resultado<(SesionParaZoom, ReunionResumen)>.Ok((sesion, reunion));
    }

    private async Task<ContextoReunion> ContextoAsync(SesionParaZoom sesion, ReunionResumen reunion, ModoTiempo modo, CancellationToken ct)
    {
        var inicio = sesion.InicioRealUtc!.Value;
        var ahora = Ahora();
        var fin = sesion.FinRealUtc ?? (ahora > inicio ? ahora : inicio);
        var matriculados = await repositorio.ListarMatriculadosActivosAsync(sesion.AsignaturaId, ct);
        return new ContextoReunion(
            reunion.IdReunionExterna,
            inicio,
            fin,
            modo,
            matriculados.Select(m => new ParticipanteConocido(m.NombreCompleto, m.EmailInstitucional)).ToList());
    }

    /// <summary>Errores del proveedor con respuesta propia; <c>null</c> para los que deben ser un 500 genérico.</summary>
    private static Resultado<T>? TraducirErrorProveedor<T>(ProveedorReunionException ex)
        => ex.CodigoEfectivo switch
        {
            ProveedorReunionException.EscenarioNoEncontrado => Resultado<T>.NoEncontrado(MensajeEscenarioNoEncontrado),
            ProveedorReunionException.ParametrosInvalidos => Validacion<T>("Parametros", "Los parámetros del generador están fuera de los límites permitidos."),
            ProveedorReunionException.ContextoInvalido => Resultado<T>.NoProcesable("El simulador no puede generar eventos para el horario real de la sesión.", CodigosZoom.ContextoInvalido),
            _ => null,
        };

    /// <summary>Regla 2 antes del bloqueo: <c>Programada</c> o <c>Cancelada</c> → 422 <c>SESION_NO_ACTIVA</c>.</summary>
    private static Resultado<ResultadoIngesta>? VerificarEstadoIngesta(SesionParaZoom sesion)
        => sesion.Estado is EstadoSesion.Programada or EstadoSesion.Cancelada || sesion.InicioRealUtc is null
            ? SesionNoActiva<ResultadoIngesta>(sesion.Estado, "no admite eventos")
            : null;

    /// <summary>Vinculación y reproceso: solo <c>EnCurso</c> o <c>Finalizada</c> (sin el margen de eventos tardíos).</summary>
    private static Resultado<ResultadoIngesta>? VerificarEstadoCorreccion(SesionParaZoom sesion)
        => sesion.Estado is EstadoSesion.EnCurso or EstadoSesion.Finalizada && sesion.InicioRealUtc is not null
            ? null
            : SesionNoActiva<ResultadoIngesta>(sesion.Estado, "solo se corrigen participaciones de sesiones en curso o finalizadas");

    private static Resultado<T> SesionNoActiva<T>(EstadoSesion estado, string motivo)
        => Resultado<T>.NoProcesable(
            string.Create(CultureInfo.InvariantCulture, $"La sesión está en estado '{estado}': {motivo}."),
            CodigosZoom.SesionNoActiva);

    /// <summary>Validación de un lote (400). Los errores no incluyen valores (pueden ser datos personales).</summary>
    private static Resultado<ResultadoIngesta>? ValidarLote(LoteEventosReunion lote, bool exigirEventos)
    {
        var errores = new Dictionary<string, string[]>();
        void Error(string clave, string mensaje)
        {
            if (errores.Count < 20)
            {
                errores[clave] = [mensaje];
            }
        }

        if (string.IsNullOrWhiteSpace(lote.Proveedor) || lote.Proveedor.Trim().Length > CodigosZoom.MaxProveedor)
        {
            Error("Proveedor", $"El proveedor es obligatorio y no puede superar {CodigosZoom.MaxProveedor} caracteres.");
        }

        if (!CodigosZoom.IdExternoValido(lote.IdReunionExterna))
        {
            Error("IdReunionExterna", MensajeIdExternoInvalido("identificador de la reunión"));
        }

        var eventos = lote.Eventos ?? [];
        if (exigirEventos && eventos.Count == 0)
        {
            Error("Eventos", "El lote debe incluir al menos un evento.");
        }

        if (eventos.Count > CodigosZoom.MaxEventosPorLote)
        {
            Error("Eventos", $"El lote no puede superar {CodigosZoom.MaxEventosPorLote} eventos.");
        }

        for (var i = 0; i < eventos.Count && errores.Count < 20; i++)
        {
            var e = eventos[i];
            var prefijo = string.Create(CultureInfo.InvariantCulture, $"Eventos[{i}].");
            if (e is null)
            {
                Error(prefijo.TrimEnd('.'), "El evento es obligatorio.");
                continue;
            }

            if (!Enum.IsDefined(e.Tipo))
            {
                Error(prefijo + "Tipo", "El tipo debe ser 'ParticipantJoined' o 'ParticipantLeft'.");
            }

            if (!CodigosZoom.IdExternoValido(e.IdParticipante))
            {
                Error(prefijo + "IdParticipante", MensajeIdExternoInvalido("identificador del participante"));
            }

            if (string.IsNullOrWhiteSpace(e.NombreMostrado) || e.NombreMostrado.Trim().Length > CodigosZoom.MaxNombreMostrado)
            {
                Error(prefijo + "NombreMostrado", $"El nombre mostrado es obligatorio y no puede superar {CodigosZoom.MaxNombreMostrado} caracteres.");
            }

            if (!string.IsNullOrWhiteSpace(e.Email) && !EmailValido(e.Email.Trim()))
            {
                Error(prefijo + "Email", "El correo no es válido.");
            }

            if (e.OcurridoEnUtc.Kind == DateTimeKind.Unspecified)
            {
                Error(prefijo + "OcurridoEnUtc", "La fecha debe incluir la zona horaria (Z o un desfase).");
            }
        }

        return errores.Count == 0 ? null : Resultado<ResultadoIngesta>.Validacion(errores);
    }

    private static bool EmailValido(string email)
        => email.Length <= CodigosZoom.MaxEmail
            && !email.Any(char.IsWhiteSpace)
            && MailAddress.TryCreate(email, out var direccion)
            && string.Equals(direccion.Address, email, StringComparison.Ordinal);

    private static string MensajeIdExternoInvalido(string campo)
        => $"El {campo} debe tener de 1 a 64 caracteres: letras sin tilde, dígitos, punto, guion bajo o guion (sin dos puntos).";

    private static List<EventoNormalizado> Normalizar(LoteEventosReunion lote)
        => lote.Eventos
            .Select(e => new EventoNormalizado(
                ClaveIdempotenciaZoom.ATipoParticipante(e.Tipo),
                e.IdParticipante,
                e.NombreMostrado.Trim(),
                string.IsNullOrWhiteSpace(e.Email) ? null : e.Email.Trim(),
                e.OcurridoEnUtc.Kind == DateTimeKind.Utc ? e.OcurridoEnUtc : e.OcurridoEnUtc.ToUniversalTime()))
            .ToList();

    private static Dictionary<string, List<EventoParticipante>> AgruparPorParticipante(IEnumerable<EventoParticipante> eventos)
        => eventos
            .GroupBy(e => e.IdParticipanteExterno, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(e => e.OcurridoEnUtc).ThenBy(e => e.ClaveIdempotencia, StringComparer.Ordinal).ToList(),
                StringComparer.Ordinal);

    private static void Identificar(EventoParticipante evento, int? estudianteId)
    {
        if (evento.EstudianteId == estudianteId)
        {
            return;
        }

        if (estudianteId is { } id)
        {
            evento.IdentificarEstudiante(id);
        }
        else
        {
            evento.QuitarIdentificacion();
        }
    }

    private static List<AnomaliaIngesta> Anomalias(IEnumerable<EventoParticipante> eventos)
        => eventos
            .Where(e => e.Anomalia is not null)
            .OrderBy(e => e.OcurridoEnUtc)
            .ThenBy(e => e.ClaveIdempotencia, StringComparer.Ordinal)
            .Select(e => new AnomaliaIngesta(
                CodigosAnomaliaEvento.ACodigo(e.Anomalia!.Value),
                e.IdParticipanteExterno,
                DateTime.SpecifyKind(e.OcurridoEnUtc, DateTimeKind.Utc)))
            .ToList();

    private static int ContarNoIdentificados(IEnumerable<EventoParticipante> eventos, IReadOnlyDictionary<string, int> vinculos)
        => eventos
            .GroupBy(e => e.IdParticipanteExterno, StringComparer.Ordinal)
            .Count(g => !vinculos.ContainsKey(g.Key) && g.All(e => e.EstudianteId is null));

    private static string GenerarIdReunion(int sesionId)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{PrefijoIdGenerado}{sesionId}-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4))}");

    private OpcionesVentanaEventos OpcionesVentana()
        => new(opcionesSesiones.Value.MinutosAnticipacionInicio, opcionesZoom.Value.MargenEventosTardiosMinutos);

    /// <summary>
    /// Guarda los cambios pendientes; un rechazo de la base revierte todo. La clave de idempotencia ya usada por otra
    /// reunión (D7-1) es un 409 <c>CONFLICTO_IDEMPOTENCIA</c> no reintentable; los demás índices únicos, 409
    /// <c>OPERACION_CONCURRENTE</c>; una clave foránea, 404.
    /// </summary>
    private async Task<Resultado<T>?> GuardarAsync<T>(int sesionId, CancellationToken ct)
    {
        switch (await unidadDeTrabajo.GuardarCambiosAsync(ct))
        {
            case ResultadoGuardado.Guardado:
                return null;
            case ResultadoGuardado.ClaveIdempotenciaDuplicada:
                LogConflictoIdempotencia(logger, sesionId);
                return Resultado<T>.Conflicto(MensajeConflictoIdempotencia, CodigosZoom.ConflictoIdempotencia);
            case ResultadoGuardado.Duplicado:
                return Resultado<T>.Conflicto(MensajeOperacionConcurrente, CodigosSesion.OperacionConcurrente);
            default:
                return Resultado<T>.NoEncontrado(MensajeSesionNoEncontrada);
        }
    }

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

    private static Resultado<T> Validacion<T>(string propiedad, string mensaje)
        => Resultado<T>.Validacion(new Dictionary<string, string[]> { [propiedad] = [mensaje] });

    private DateTime Ahora() => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Sesión que el solicitante puede gestionar (Administrador, o el Docente de la asignatura), o <c>null</c>.</summary>
    private async Task<SesionParaZoom?> SesionGestionableAsync(int sesionId, Solicitante solicitante, CancellationToken ct)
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

    /// <summary>Evento del lote ya validado y convertido (tipo persistido, textos recortados e instante UTC).</summary>
    private sealed record EventoNormalizado(TipoEventoParticipante Tipo, string IdParticipante, string NombreMostrado, string? Email, DateTime OcurridoEnUtc);

    /// <summary>
    /// Regla 6: un participante se identifica (a) por su vínculo manual o (b) por el primer correo no nulo de sus
    /// eventos, comparado sin distinguir mayúsculas y sin espacios extremos con el correo institucional de un
    /// estudiante activo con matrícula Activa en la asignatura. Un vínculo con un estudiante que ya no está
    /// matriculado no identifica (nunca se asocia a estudiantes sin matrícula activa).
    /// </summary>
    private sealed class Identificador
    {
        private readonly IReadOnlyDictionary<string, int> _vinculos;
        private readonly HashSet<int> _matriculados;
        private readonly Dictionary<string, int> _porCorreo;

        public Identificador(IReadOnlyDictionary<string, int> vinculos, IReadOnlyList<EstudianteMatriculado> matriculados)
        {
            _vinculos = vinculos;
            _matriculados = matriculados.Select(m => m.Id).ToHashSet();
            _porCorreo = new Dictionary<string, int>(StringComparer.Ordinal);
            var repetidos = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in matriculados)
            {
                var correo = NormalizarCorreo(m.EmailInstitucional);
                if (correo.Length == 0)
                {
                    continue;
                }

                // Un correo compartido por dos estudiantes es ambiguo: no identifica a ninguno.
                if (!_porCorreo.TryAdd(correo, m.Id))
                {
                    repetidos.Add(correo);
                }
            }

            foreach (var correo in repetidos)
            {
                _porCorreo.Remove(correo);
            }
        }

        public int? Resolver(string idParticipante, IReadOnlyList<EventoParticipante> eventosOrdenados)
        {
            if (_vinculos.TryGetValue(idParticipante, out var vinculado))
            {
                return _matriculados.Contains(vinculado) ? vinculado : null;
            }

            var correo = eventosOrdenados.Select(e => e.Email).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));
            return correo is not null && _porCorreo.TryGetValue(NormalizarCorreo(correo), out var estudiante) ? estudiante : null;
        }

        private static string NormalizarCorreo(string? correo) => (correo ?? string.Empty).Trim().ToLowerInvariant();
    }

    [LoggerMessage(EventId = 7001, Level = LogLevel.Information, Message = "Reunion simulada registrada. SesionId={SesionId}, ReunionId={ReunionId}")]
    private static partial void LogReunionCreada(ILogger logger, int sesionId, int reunionId);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Information, Message = "Ingesta de eventos. SesionId={SesionId}, ReunionId={ReunionId}, Recibidos={Recibidos}, Nuevos={Nuevos}, Duplicados={Duplicados}, Aceptados={Aceptados}, Rechazados={Rechazados}")]
    private static partial void LogIngesta(ILogger logger, int sesionId, int reunionId, int recibidos, int nuevos, int duplicados, int aceptados, int rechazados);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Information, Message = "Participante vinculado. SesionId={SesionId}, ReunionId={ReunionId}, EstudianteId={EstudianteId}")]
    private static partial void LogParticipanteVinculado(ILogger logger, int sesionId, int reunionId, int estudianteId);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Warning, Message = "Conflicto de idempotencia: una clave del lote ya pertenece a otra reunion; no se guardo nada. SesionId={SesionId}")]
    private static partial void LogConflictoIdempotencia(ILogger logger, int sesionId);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Information, Message = "Participaciones reprocesadas. SesionId={SesionId}, ReunionId={ReunionId}, Creadas={Creadas}, Actualizadas={Actualizadas}, Eliminadas={Eliminadas}")]
    private static partial void LogReproceso(ILogger logger, int sesionId, int reunionId, int creadas, int actualizadas, int eliminadas);
}
