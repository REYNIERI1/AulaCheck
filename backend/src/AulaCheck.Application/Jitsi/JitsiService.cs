using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Jitsi;

/// <summary>Enlace de ingreso a una reunión real.</summary>
/// <param name="Url">URL con el JWT (vigencia corta; no registrar en logs).</param>
/// <param name="Sala">Nombre de la sala.</param>
/// <param name="Moderador">Si entra como moderador (solo el docente de la asignatura).</param>
/// <param name="Proveedor">Proveedor (<c>JitsiJaaS</c>).</param>
public sealed record EnlaceReunion(string Url, string Sala, bool Moderador, string Proveedor)
{
    /// <summary>Representación segura para logs: sin la URL (lleva un token).</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Sala = ").Append(Sala).Append(", Moderador = ").Append(Moderador);
        return true;
    }
}

/// <summary>Resultado de procesar un webhook de JaaS; define el código HTTP que se devuelve.</summary>
public enum ResultadoWebhook
{
    /// <summary>Evento guardado (o ya guardado antes): 200.</summary>
    Aceptado,

    /// <summary>Autentico pero irrelevante (otro tipo, otra app, sala desconocida, sesión cerrada): 200 sin guardar.</summary>
    Ignorado,

    /// <summary>Fallo transitorio: 503 para que JaaS reintente.</summary>
    Reintentar,
}

/// <summary>
/// Reuniones REALES con Jitsi as a Service: creación de la sala, enlace de ingreso por rol y recepción de los eventos
/// de entrada y salida (webhooks). La asistencia se calcula con el mismo motor de siempre; el simulador de Zoom no
/// cambia. Los logs solo registran identificadores y conteos.
/// </summary>
public sealed partial class JitsiService(
    IngestaZoomService zoom,
    IIngestaZoomRepository repositorio,
    IPerfilesAcademicos perfiles,
    IEmisorEnlacesReunion emisor,
    IOptions<JitsiOptions> opciones,
    ILogger<JitsiService> logger)
{
    /// <summary>Mensaje cuando la integración está apagada.</summary>
    public const string MensajeNoHabilitado = "La integración con Jitsi no está habilitada en este entorno.";

    /// <summary>Código del 422 cuando la integración está apagada.</summary>
    public const string CodigoNoHabilitado = "JITSI_NO_HABILITADO";

    private const string MensajeSesionNoEncontrada = "La sesión no existe.";
    private const string MensajeSinReunion = "La sesión no tiene una reunión de Jitsi.";

    /// <summary>Crea la reunión real de la sesión (Administrador o docente de la asignatura).</summary>
    public async Task<Resultado<ReunionResumen>> CrearReunionAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (!emisor.Habilitado)
        {
            return Resultado<ReunionResumen>.NoProcesable(MensajeNoHabilitado, CodigoNoHabilitado);
        }

        var sala = string.Create(CultureInfo.InvariantCulture, $"aulacheck-s{sesionId}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}");
        return await zoom.CrearReunionConProveedorAsync(sesionId, JitsiOptions.Proveedor, sala, solicitante, cancellationToken);
    }

    /// <summary>
    /// Enlace de ingreso. El docente de la asignatura (sesión Programada o En curso) entra como moderador; un
    /// estudiante con matrícula Activa, solo con la sesión En curso. Cualquier otro caso se trata como inexistente.
    /// </summary>
    public async Task<Resultado<EnlaceReunion>> UnirseAsync(int sesionId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (!emisor.Habilitado)
        {
            return Resultado<EnlaceReunion>.NoProcesable(MensajeNoHabilitado, CodigoNoHabilitado);
        }

        var sesion = sesionId > 0 ? await repositorio.ObtenerSesionAsync(sesionId, cancellationToken) : null;
        var reunion = sesion is null ? null : await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (sesion is null || reunion is null || !string.Equals(reunion.Proveedor, JitsiOptions.Proveedor, StringComparison.Ordinal))
        {
            return Resultado<EnlaceReunion>.NoEncontrado(sesion is null ? MensajeSesionNoEncontrada : MensajeSinReunion);
        }

        IdentidadReunion identidad;
        bool moderador;
        switch (solicitante.Rol)
        {
            case RolUsuario.Docente:
            {
                var docente = await perfiles.ObtenerDocentePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken);
                var datos = docente is not null && docente.Id == sesion.DocenteId
                    ? await repositorio.ObtenerIdentidadUsuarioAsync(solicitante.UsuarioId, cancellationToken)
                    : null;
                if (datos is null)
                {
                    return Resultado<EnlaceReunion>.NoEncontrado(MensajeSesionNoEncontrada);
                }

                if (sesion.Estado is not (EstadoSesion.Programada or EstadoSesion.EnCurso))
                {
                    return Resultado<EnlaceReunion>.NoProcesable(
                        $"La sesión está en estado '{sesion.Estado}': ya no se puede entrar a la reunión.", CodigosZoom.SesionNoActiva);
                }

                identidad = new IdentidadReunion(string.Create(CultureInfo.InvariantCulture, $"doc-{docente!.Id}"), datos.NombreCompleto, datos.Email);
                moderador = true;
                break;
            }

            case RolUsuario.Estudiante:
            {
                var perfil = await perfiles.ObtenerEstudiantePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken);
                var matriculados = perfil is null ? [] : await repositorio.ListarMatriculadosActivosAsync(sesion.AsignaturaId, cancellationToken);
                var yo = perfil is null ? null : matriculados.FirstOrDefault(m => m.Id == perfil.Id);
                if (yo is null)
                {
                    return Resultado<EnlaceReunion>.NoEncontrado(MensajeSesionNoEncontrada);
                }

                if (sesion.Estado != EstadoSesion.EnCurso)
                {
                    return Resultado<EnlaceReunion>.NoProcesable(
                        "La clase aún no ha comenzado o ya terminó: no se puede entrar a la reunión.", CodigosZoom.SesionNoActiva);
                }

                identidad = new IdentidadReunion(string.Create(CultureInfo.InvariantCulture, $"est-{yo.Id}"), yo.NombreCompleto, yo.EmailInstitucional);
                moderador = false;
                break;
            }

            default:
                return Resultado<EnlaceReunion>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        var url = emisor.CrearEnlace(reunion.IdReunionExterna, identidad, moderador);
        LogEnlaceEmitido(logger, sesionId, moderador);
        return Resultado<EnlaceReunion>.Ok(new EnlaceReunion(url, reunion.IdReunionExterna, moderador, JitsiOptions.Proveedor));
    }

    /// <summary>Sesiones En curso del estudiante que tienen reunión de Jitsi (para el botón «Unirme»).</summary>
    public async Task<Resultado<IReadOnlyList<SesionEnCursoEstudiante>>> ListarEnCursoDeEstudianteAsync(Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (solicitante.Rol != RolUsuario.Estudiante)
        {
            return Resultado<IReadOnlyList<SesionEnCursoEstudiante>>.NoEncontrado("El perfil de estudiante no existe.");
        }

        var perfil = await perfiles.ObtenerEstudiantePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken);
        if (perfil is null)
        {
            return Resultado<IReadOnlyList<SesionEnCursoEstudiante>>.NoEncontrado("El perfil de estudiante no existe.");
        }

        var lista = await repositorio.ListarSesionesEnCursoDeEstudianteAsync(perfil.Id, JitsiOptions.Proveedor, cancellationToken);
        return Resultado<IReadOnlyList<SesionEnCursoEstudiante>>.Ok(lista);
    }

    /// <summary>
    /// Procesa un webhook YA autenticado: convierte <c>PARTICIPANT_JOINED/LEFT</c> en un evento normalizado y lo ingiere
    /// con la misma lógica del simulador (identificación por correo, duplicados, ventana de la sesión).
    /// </summary>
    public async Task<ResultadoWebhook> ProcesarWebhookAsync(string cuerpoJson, CancellationToken cancellationToken = default)
    {
        var lote = ConvertirWebhook(cuerpoJson, opciones.Value.AppId);
        if (lote is null)
        {
            return ResultadoWebhook.Ignorado;
        }

        var resultado = await zoom.IngerirAsync(lote, cancellationToken);
        if (resultado.EsCorrecto)
        {
            LogEventoIngerido(logger, lote.IdReunionExterna);
            return ResultadoWebhook.Aceptado;
        }

        if (resultado.Tipo == TipoResultado.Conflicto && resultado.Codigo == AulaCheck.Application.Sesiones.CodigosSesion.OperacionConcurrente)
        {
            return ResultadoWebhook.Reintentar;
        }

        // Reunión desconocida, sesión cerrada, formato no válido…: reintentar no cambiaría el resultado.
        LogEventoIgnorado(logger, lote.IdReunionExterna, resultado.Tipo.ToString());
        return ResultadoWebhook.Ignorado;
    }

    /// <summary>Convierte el cuerpo de un webhook en un lote de un evento, o <c>null</c> si no corresponde.</summary>
    public static LoteEventosReunion? ConvertirWebhook(string cuerpoJson, string appId)
    {
        JsonNode? raiz;
        try
        {
            raiz = JsonNode.Parse(cuerpoJson);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        if (raiz is not JsonObject)
        {
            return null;
        }

        var tipo = Texto(raiz["eventType"]) switch
        {
            "PARTICIPANT_JOINED" => TipoEventoReunion.ParticipantJoined,
            "PARTICIPANT_LEFT" => TipoEventoReunion.ParticipantLeft,
            _ => (TipoEventoReunion?)null,
        };
        var fqn = Texto(raiz["fqn"]);
        var prefijo = appId + "/";
        if (tipo is null || fqn is null || !fqn.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sala = fqn[prefijo.Length..];
        var datos = raiz["data"] as JsonObject;
        var participante = Saneado(Texto(datos?["participantId"]) ?? Texto(datos?["participantJid"]) ?? Texto(datos?["id"]));
        var ocurrido = Instante(raiz["timestamp"]);
        if (!CodigosZoom.IdExternoValido(sala) || participante is null || ocurrido is null)
        {
            return null;
        }

        var nombre = Texto(datos?["name"]) ?? "Participante";
        if (nombre.Length > CodigosZoom.MaxNombreMostrado)
        {
            nombre = nombre[..CodigosZoom.MaxNombreMostrado];
        }

        var email = Texto(datos?["email"]);
        if (email is { Length: > CodigosZoom.MaxEmail })
        {
            email = null;
        }

        var evento = new EventoReunionExterno(tipo.Value, participante, nombre, email, ocurrido.Value);
        return new LoteEventosReunion(JitsiOptions.Proveedor, sala, [evento]);
    }

    private static string? Texto(JsonNode? n)
    {
        if (n is not JsonValue v)
        {
            return null;
        }

        var s = v.TryGetValue<string>(out var str) ? str : v.ToString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>Identificador de participante válido para la ingesta (<c>[A-Za-z0-9._-]{1,64}</c>).</summary>
    private static string? Saneado(string? id)
    {
        if (id is null)
        {
            return null;
        }

        var limpio = new string(id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').ToArray());
        return limpio.Length == 0 ? null : limpio.Length > 64 ? limpio[^64..] : limpio;
    }

    /// <summary>El <c>timestamp</c> de JaaS es un entero Unix: milisegundos si es muy grande, segundos si no.</summary>
    private static DateTime? Instante(JsonNode? n)
    {
        if (n is not JsonValue v)
        {
            return null;
        }

        long t;
        if (!v.TryGetValue(out t) && !long.TryParse(v.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out t))
        {
            return null;
        }

        try
        {
            return t > 100_000_000_000L
                ? DateTimeOffset.FromUnixTimeMilliseconds(t).UtcDateTime
                : DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Enlace Jitsi emitido para la sesión {SesionId} (moderador: {Moderador}).")]
    private static partial void LogEnlaceEmitido(ILogger logger, int sesionId, bool moderador);

    [LoggerMessage(Level = LogLevel.Information, Message = "Evento Jitsi ingerido en la sala {Sala}.")]
    private static partial void LogEventoIngerido(ILogger logger, string sala);

    [LoggerMessage(Level = LogLevel.Information, Message = "Evento Jitsi ignorado en la sala {Sala} ({Motivo}).")]
    private static partial void LogEventoIgnorado(ILogger logger, string sala, string motivo);
}
