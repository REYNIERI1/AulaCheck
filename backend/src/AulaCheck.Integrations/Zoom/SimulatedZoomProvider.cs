using System.Text.Json;
using AulaCheck.Application.Abstractions.Integrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AulaCheck.Integrations.Zoom;

/// <summary>
/// SIMULADOR de Zoom: implementa <see cref="IMeetingEventSource"/> con escenarios JSON ficticios "tipo Zoom"
/// (<c>simulators/data/zoom/escenarios/&lt;nombre&gt;.json</c>) y un generador aleatorio reproducible. No se conecta a
/// Zoom ni a ningún servicio externo.
/// <list type="bullet">
/// <item>Traduce el formato tipo Zoom (<c>meeting.participant_joined</c>/<c>meeting.participant_left</c>) a los
/// eventos neutrales del puerto. No aplica reglas de ingesta (ventana, duplicados, intervalos): eso lo decide el motor.</item>
/// <item>Los marcadores <c>{matriculado:N}</c> se sustituyen por el N-ésimo de <see cref="ContextoReunion.Matriculados"/>;
/// si no hay suficientes, los eventos de ese participante se omiten (sin excepción) y se informa cuántos en <see cref="LoteEventosReunion.ParticipantesOmitidos"/>.</item>
/// <item>Ante cualquier problema lanza <see cref="ProveedorReunionException"/> con un mensaje genérico (sin rutas
/// absolutas ni datos personales) y su <see cref="ProveedorReunionException.Codigo"/>.</item>
/// </list>
/// </summary>
public sealed partial class SimulatedZoomProvider : IMeetingEventSource
{
    /// <summary>Nombre del proveedor simulado.</summary>
    public const string NombreProveedor = "ZoomSimulator";

    /// <summary>Tamaño máximo de un archivo de escenario.</summary>
    public const long TamanoMaximoArchivo = 1024 * 1024;

    /// <summary>Máximo de escenarios que se listan (protección ante carpetas anómalas).</summary>
    public const int MaximoEscenarios = 100;

    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNameCaseInsensitive = false,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 16,
    };

    private readonly string _rutaDatos;
    private readonly string _contentRootPath;
    private readonly ILogger<SimulatedZoomProvider> _logger;

    /// <summary>Crea el proveedor simulado.</summary>
    /// <param name="opciones">Opciones del simulador (<c>Integrations:Zoom:RutaDatos</c>).</param>
    /// <param name="contentRootPath">Raíz del contenido de la aplicación; base de las rutas relativas.</param>
    /// <param name="logger">Logger opcional (solo registra conteos, nunca datos personales).</param>
    public SimulatedZoomProvider(ZoomSimulatorOptions opciones, string contentRootPath, ILogger<SimulatedZoomProvider>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(contentRootPath);
        _rutaDatos = opciones.RutaDatos;
        _contentRootPath = contentRootPath;
        _logger = logger ?? NullLogger<SimulatedZoomProvider>.Instance;
    }

    /// <inheritdoc />
    public string Proveedor => NombreProveedor;

    /// <inheritdoc />
    public IReadOnlyList<EscenarioReunion> ListarEscenarios()
    {
        var carpeta = CarpetaEscenarios();

        string[] archivos;
        try
        {
            archivos = Directory.GetFiles(carpeta, "*" + ZoomDataPathResolver.Extension, SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex) when (EsErrorDeEntradaSalida(ex))
        {
            throw new ProveedorReunionException(ProveedorReunionException.LecturaFallida,
                "No se pudo listar la carpeta de escenarios del simulador de Zoom.");
        }

        // Solo los archivos con nombre válido; los demás se ignoran. Orden ordinal: listado estable.
        var nombres = archivos
            .Select(Path.GetFileNameWithoutExtension)
            .Where(ZoomDataPathResolver.NombreValido)
            .Select(n => n!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .Take(MaximoEscenarios)
            .ToList();

        var resultado = new List<EscenarioReunion>(nombres.Count);
        foreach (var nombre in nombres)
        {
            var escenario = Cargar(carpeta, nombre);
            resultado.Add(new EscenarioReunion(escenario.Nombre, escenario.Descripcion, escenario.DuracionNominalMinutos,
                escenario.Participantes, escenario.Eventos.Count));
        }

        return resultado;
    }

    /// <inheritdoc />
    public LoteEventosReunion ObtenerEscenario(string nombre, ContextoReunion contexto)
    {
        if (!ZoomDataPathResolver.NombreValido(nombre))
        {
            throw NoEncontrado();
        }

        var (inicio, fin, matriculados) = ValidarContexto(contexto);
        var escenario = Cargar(CarpetaEscenarios(), nombre);

        var eventos = new List<EventoReunionExterno>(escenario.Eventos.Count);
        var omitidos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var evento in escenario.Eventos)
        {
            ParticipanteConocido? matriculado = null;
            if (evento.Marcador is int n)
            {
                if (n > matriculados.Count)
                {
                    omitidos.Add(evento.IdParticipante);
                    continue;
                }

                matriculado = matriculados[n - 1];
            }

            var nombreMostrado = evento.MarcadorNombre is not null ? matriculado!.NombreCompleto : evento.NombreLiteral!;
            var email = evento.MarcadorEmail is not null ? matriculado!.EmailInstitucional : evento.EmailLiteral;
            var instante = CalcularInstante(evento.DesfaseMinutos, escenario.DuracionNominalMinutos, inicio, fin, contexto.Modo);
            eventos.Add(new EventoReunionExterno(evento.Tipo, evento.IdParticipante, nombreMostrado, email, instante));
        }

        if (omitidos.Count > 0)
        {
            LogParticipantesOmitidos(_logger, nombre, omitidos.Count, matriculados.Count);
        }

        return new LoteEventosReunion(NombreProveedor, contexto.IdReunionExterna, eventos, omitidos.Count);
    }

    /// <inheritdoc />
    public LoteEventosReunion GenerarAleatorio(ParametrosGeneracion parametros, ContextoReunion contexto)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        GeneradorEventosAleatorios.ValidarParametros(parametros);
        var (inicio, fin, matriculados) = ValidarContexto(contexto);
        if (fin < inicio)
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido,
                "El fin efectivo de la reunión es anterior a su inicio real.");
        }

        var eventos = GeneradorEventosAleatorios.Generar(parametros, inicio, fin, matriculados);
        // Participantes pedidos que no se generaron por falta de matriculados (cada generado tiene al menos un evento).
        var generados = eventos.Select(e => e.IdParticipante).Distinct(StringComparer.Ordinal).Count();
        return new LoteEventosReunion(NombreProveedor, contexto.IdReunionExterna, eventos, parametros.Participantes - generados);
    }

    /// <summary>
    /// Convierte un desfase del escenario en un instante UTC.
    /// <list type="bullet">
    /// <item><see cref="ModoTiempo.Real"/>: <c>InicioReal + desfase</c>.</item>
    /// <item><see cref="ModoTiempo.Escalado"/>: <c>InicioReal + desfase / DuracionNominal × (FinEfectivo − InicioReal)</c>,
    /// y nunca después de <c>FinEfectivo</c>.</item>
    /// </list>
    /// En ambos modos el desfase resultante se redondea al segundo (punto medio, lejos de cero).
    /// </summary>
    internal static DateTime CalcularInstante(double desfaseMinutos, int duracionNominalMinutos, DateTime inicioUtc, DateTime finUtc, ModoTiempo modo)
    {
        var segundos = modo switch
        {
            ModoTiempo.Real => desfaseMinutos * 60d,
            ModoTiempo.Escalado => desfaseMinutos / duracionNominalMinutos * (finUtc - inicioUtc).TotalSeconds,
            _ => throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido, "Modo de tiempo no válido."),
        };

        try
        {
            var instante = inicioUtc.AddSeconds(Math.Round(segundos, MidpointRounding.AwayFromZero));
            if (modo == ModoTiempo.Escalado && instante > finUtc)
            {
                instante = finUtc;
            }

            return instante;
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido,
                "Los horarios de la reunión no permiten calcular los instantes del escenario.");
        }
    }

    private static (DateTime Inicio, DateTime Fin, IReadOnlyList<ParticipanteConocido> Matriculados) ValidarContexto(ContextoReunion contexto)
    {
        if (contexto is null)
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido, "Falta el contexto de la reunión.");
        }

        if (string.IsNullOrWhiteSpace(contexto.IdReunionExterna))
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido, "Falta el identificador de la reunión.");
        }

        if (!Enum.IsDefined(contexto.Modo))
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido, "Modo de tiempo no válido.");
        }

        var inicio = ComoUtc(contexto.InicioRealUtc);
        var fin = ComoUtc(contexto.FinEfectivoUtc);
        if (contexto.Modo == ModoTiempo.Escalado && fin < inicio)
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido,
                "El fin efectivo de la reunión es anterior a su inicio real.");
        }

        var matriculados = contexto.Matriculados ?? [];
        if (matriculados.Any(m => m is null || string.IsNullOrWhiteSpace(m.NombreCompleto) || string.IsNullOrWhiteSpace(m.EmailInstitucional)))
        {
            throw new ProveedorReunionException(ProveedorReunionException.ContextoInvalido,
                "La lista de matriculados contiene elementos incompletos.");
        }

        return (inicio, fin, matriculados);
    }

    private static DateTime ComoUtc(DateTime valor) => valor.Kind switch
    {
        DateTimeKind.Utc => valor,
        DateTimeKind.Local => valor.ToUniversalTime(),
        _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc),
    };

    private string CarpetaEscenarios()
        => ZoomDataPathResolver.ResolverCarpetaEscenarios(_rutaDatos, _contentRootPath)
            ?? throw new ProveedorReunionException(ProveedorReunionException.LecturaFallida,
                "No se encontró la carpeta de escenarios del simulador de Zoom (Integrations:Zoom:RutaDatos).");

    private static EscenarioZoom Cargar(string carpeta, string nombre)
    {
        var ruta = ZoomDataPathResolver.ArchivoEscenario(carpeta, nombre) ?? throw NoEncontrado();
        var archivo = nombre + ZoomDataPathResolver.Extension;

        EscenarioZoomDto? dto;
        try
        {
            var info = new FileInfo(ruta);
            if (!info.Exists)
            {
                throw NoEncontrado();
            }

            if (info.Length > TamanoMaximoArchivo)
            {
                throw new ProveedorReunionException(ProveedorReunionException.LecturaFallida,
                    $"El escenario '{archivo}' del simulador de Zoom supera el tamaño máximo permitido.");
            }

            using var stream = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read);
            dto = JsonSerializer.Deserialize<EscenarioZoomDto>(stream, OpcionesJson);
        }
        catch (JsonException ex)
        {
            // Solo el nombre del archivo y la línea; el mensaje interno no se propaga.
            var linea = ex.LineNumber is long l ? $" (línea {l + 1})" : string.Empty;
            throw new ProveedorReunionException(ProveedorReunionException.FormatoInvalido,
                $"El escenario '{archivo}' del simulador de Zoom no es un JSON válido o no tiene el formato esperado{linea}.");
        }
        catch (Exception ex) when (EsErrorDeEntradaSalida(ex))
        {
            // Los mensajes de E/S incluyen la ruta absoluta: no se propagan.
            throw new ProveedorReunionException(ProveedorReunionException.LecturaFallida,
                $"No se pudo leer el escenario '{archivo}' del simulador de Zoom.");
        }

        if (dto is null)
        {
            throw new ProveedorReunionException(ProveedorReunionException.FormatoInvalido,
                $"El escenario '{archivo}' del simulador de Zoom está vacío o es null.");
        }

        return InterpreteEscenarioZoom.Interpretar(dto, nombre, archivo);
    }

    private static bool EsErrorDeEntradaSalida(Exception ex)
        => ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException or ArgumentException;

    private static ProveedorReunionException NoEncontrado()
        => new ProveedorReunionException(ProveedorReunionException.EscenarioNoEncontrado,
            "No existe el escenario solicitado en el simulador de Zoom.");

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Simulador de Zoom: en el escenario '{Escenario}' se omitieron {Omitidos} participantes porque la asignatura tiene {Matriculados} matriculados activos.")]
    private static partial void LogParticipantesOmitidos(ILogger logger, string escenario, int omitidos, int matriculados);
}
