using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Zoom;

/// <summary>Evento aceptado de un participante, como entrada de <see cref="ConstructorIntervalos"/>.</summary>
/// <param name="ClaveIdempotencia">Clave única del evento; identifica el evento en
/// <see cref="ResultadoIntervalos.AnomaliasPorEvento"/> y desempata el orden.</param>
/// <param name="Tipo">Ingreso o salida.</param>
/// <param name="OcurridoEnUtc">Instante del evento, tal como se guardó.</param>
public sealed record EventoParaIntervalo(string ClaveIdempotencia, TipoEventoParticipante Tipo, DateTime OcurridoEnUtc);

/// <summary>Participante de la reunión con su estudiante resuelto y sus eventos <b>aceptados</b>.</summary>
/// <param name="IdParticipante">Identificador externo del participante (único dentro de la reunión).</param>
/// <param name="EstudianteId">Estudiante resuelto (vínculo manual o correo), o <c>null</c> si no está identificado.</param>
/// <param name="EventosAceptados">Sus eventos aceptados (en cualquier orden). Los rechazados no se pasan.</param>
public sealed record ParticipanteParaIntervalos(string IdParticipante, int? EstudianteId, IReadOnlyList<EventoParaIntervalo> EventosAceptados);

/// <summary>Horarios reales y estado de la sesión.</summary>
/// <param name="Estado"><c>EnCurso</c>, <c>Finalizada</c> o <c>Procesada</c>.</param>
/// <param name="InicioRealUtc">Inicio real.</param>
/// <param name="FinRealUtc">Fin real (obligatorio salvo en <c>EnCurso</c>, donde se ignora).</param>
public sealed record SesionIntervalos(EstadoSesion Estado, DateTime InicioRealUtc, DateTime? FinRealUtc);

/// <summary>Intervalo de conexión <c>[EntradaUtc, SalidaUtc]</c>; <c>SalidaUtc = null</c> si sigue abierto.</summary>
/// <param name="EntradaUtc">Entrada.</param>
/// <param name="SalidaUtc">Salida, o <c>null</c>.</param>
public sealed record IntervaloConexion(DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary>Resultado de <see cref="ConstructorIntervalos.Construir"/>.</summary>
/// <param name="IntervalosPorEstudiante">
/// Para <b>cada</b> estudiante identificado de la entrada, su lista definitiva de intervalos (unidos y en orden
/// cronológico). Puede estar vacía: así el conciliador elimina las participaciones que sobran.
/// </param>
/// <param name="AnomaliasPorEvento">
/// Para <b>cada</b> evento de la entrada (identificado o no), su anomalía recalculada (<c>INGRESO_REPETIDO</c>,
/// <c>SALIDA_SIN_ENTRADA</c>, <c>AJUSTADO_AL_INICIO</c>, <c>AJUSTADO_AL_FIN</c>) o <c>null</c>, por clave de idempotencia.
/// </param>
public sealed record ResultadoIntervalos(
    IReadOnlyDictionary<int, IReadOnlyList<IntervaloConexion>> IntervalosPorEstudiante,
    IReadOnlyDictionary<string, AnomaliaEvento?> AnomaliasPorEvento)
{
    /// <summary><c>reconexiones = intervalos − 1</c> (0 si no tiene intervalos).</summary>
    public int Reconexiones(int estudianteId)
        => IntervalosPorEstudiante.TryGetValue(estudianteId, out var lista) ? Math.Max(0, lista.Count - 1) : 0;
}

/// <summary>
/// Construcción pura y determinista de los intervalos de conexión (reglas 7 y 8 de la ingesta de la Fase 7).
/// </summary>
/// <remarks>
/// <para>Por participante, sus eventos aceptados se recorren en orden cronológico; en el mismo instante, la
/// <c>Salida</c> va antes que el <c>Ingreso</c> (y luego por clave, en orden ordinal).</para>
/// <list type="bullet">
/// <item><c>Ingreso</c> sin intervalo abierto: abre uno en <c>max(t, InicioReal)</c> (<c>AJUSTADO_AL_INICIO</c> si
/// <c>t &lt; InicioReal</c>). Con la sesión finalizada, un ingreso posterior a <c>FinReal</c> se ajusta a
/// <c>FinReal</c> (<c>AJUSTADO_AL_FIN</c>; no debería llegar porque el clasificador lo rechaza).</item>
/// <item><c>Ingreso</c> con el intervalo abierto: se ignora (<c>INGRESO_REPETIDO</c>).</item>
/// <item><c>Salida</c> con el intervalo abierto: lo cierra en <c>t</c>, ajustado a <c>[InicioReal, FinReal]</c>
/// (<c>AJUSTADO_AL_INICIO</c> / <c>AJUSTADO_AL_FIN</c>).</item>
/// <item><c>Salida</c> sin intervalo abierto: se ignora (<c>SALIDA_SIN_ENTRADA</c>); no se inventan intervalos.</item>
/// <item>Al terminar, un intervalo abierto queda con salida <c>null</c> si la sesión está <c>EnCurso</c>, o se cierra
/// en <c>FinReal</c> si está <c>Finalizada</c>/<c>Procesada</c>.</item>
/// </list>
/// <para>Después, los intervalos de todos los participantes de un mismo estudiante se unen cuando se solapan o se
/// tocan (<c>siguiente.Entrada ≤ actual.Salida</c>; un intervalo abierto absorbe a los posteriores). Los intervalos
/// de duración cero que quedan aislados se descartan (no aportan tiempo de conexión).</para>
/// <para>Las anomalías se calculan también para los participantes no identificados (sirven para la línea de
/// tiempo); sus intervalos no producen participaciones.</para>
/// </remarks>
public static class ConstructorIntervalos
{
    /// <summary>Construye los intervalos y las anomalías.</summary>
    /// <exception cref="ArgumentException">
    /// Si el estado no es <c>EnCurso</c>, <c>Finalizada</c> o <c>Procesada</c>; si falta <c>FinReal</c> cuando hace
    /// falta o es anterior al inicio; si un participante o una clave de evento se repite, o falta algún dato.
    /// </exception>
    public static ResultadoIntervalos Construir(IEnumerable<ParticipanteParaIntervalos> participantes, SesionIntervalos sesion)
    {
        ArgumentNullException.ThrowIfNull(participantes);
        ArgumentNullException.ThrowIfNull(sesion);

        var inicio = sesion.InicioRealUtc;
        DateTime? fin = sesion.Estado switch
        {
            EstadoSesion.EnCurso => null,
            EstadoSesion.Finalizada or EstadoSesion.Procesada =>
                sesion.FinRealUtc ?? throw new ArgumentException("La sesión finalizada no tiene fin real.", nameof(sesion)),
            _ => throw new ArgumentException("Solo se construyen intervalos de sesiones en curso, finalizadas o procesadas.", nameof(sesion)),
        };

        if (fin < inicio)
        {
            throw new ArgumentException("El fin real es anterior al inicio real.", nameof(sesion));
        }

        var anomalias = new Dictionary<string, AnomaliaEvento?>(StringComparer.Ordinal);
        var participantesVistos = new HashSet<string>(StringComparer.Ordinal);
        var brutosPorEstudiante = new SortedDictionary<int, List<IntervaloConexion>>();

        foreach (var participante in participantes)
        {
            ArgumentNullException.ThrowIfNull(participante);
            ArgumentException.ThrowIfNullOrWhiteSpace(participante.IdParticipante);
            ArgumentNullException.ThrowIfNull(participante.EventosAceptados);
            if (!participantesVistos.Add(participante.IdParticipante))
            {
                throw new ArgumentException("Participante repetido en la entrada.", nameof(participantes));
            }

            var intervalos = ConstruirParticipante(participante.EventosAceptados, inicio, fin, anomalias);

            if (participante.EstudianteId is { } estudianteId)
            {
                if (!brutosPorEstudiante.TryGetValue(estudianteId, out var lista))
                {
                    lista = [];
                    brutosPorEstudiante.Add(estudianteId, lista);
                }

                lista.AddRange(intervalos);
            }
        }

        var resultado = new Dictionary<int, IReadOnlyList<IntervaloConexion>>();
        foreach (var (estudianteId, brutos) in brutosPorEstudiante)
        {
            resultado.Add(estudianteId, Unir(brutos));
        }

        return new ResultadoIntervalos(resultado, anomalias);
    }

    private static List<IntervaloConexion> ConstruirParticipante(
        IReadOnlyList<EventoParaIntervalo> eventos,
        DateTime inicio,
        DateTime? fin,
        Dictionary<string, AnomaliaEvento?> anomalias)
    {
        var ordenados = eventos
            .Select(evento => evento ?? throw new ArgumentException("Evento nulo en la entrada.", nameof(eventos)))
            .OrderBy(evento => evento.OcurridoEnUtc)
            .ThenBy(evento => evento.Tipo == TipoEventoParticipante.Salida ? 0 : 1)
            .ThenBy(evento => evento.ClaveIdempotencia, StringComparer.Ordinal)
            .ToList();

        var intervalos = new List<IntervaloConexion>();
        DateTime? abierto = null;

        foreach (var evento in ordenados)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(evento.ClaveIdempotencia);
            if (anomalias.ContainsKey(evento.ClaveIdempotencia))
            {
                throw new ArgumentException("Clave de idempotencia repetida en la entrada.", nameof(eventos));
            }

            AnomaliaEvento? anomalia;
            switch (evento.Tipo)
            {
                case TipoEventoParticipante.Ingreso when abierto is not null:
                    anomalia = AnomaliaEvento.IngresoRepetido;
                    break;

                case TipoEventoParticipante.Ingreso:
                    (abierto, anomalia) = Ajustar(evento.OcurridoEnUtc, inicio, fin);
                    break;

                case TipoEventoParticipante.Salida when abierto is null:
                    anomalia = AnomaliaEvento.SalidaSinEntrada;
                    break;

                case TipoEventoParticipante.Salida:
                    (var salida, anomalia) = Ajustar(evento.OcurridoEnUtc, inicio, fin);
                    intervalos.Add(new IntervaloConexion(abierto!.Value, salida));
                    abierto = null;
                    break;

                default:
                    throw new ArgumentException("Tipo de evento no válido.", nameof(eventos));
            }

            anomalias.Add(evento.ClaveIdempotencia, anomalia);
        }

        if (abierto is not null)
        {
            intervalos.Add(new IntervaloConexion(abierto.Value, fin));
        }

        return intervalos;
    }

    /// <summary>Ajusta un instante a <c>[inicio, fin]</c> e informa la anomalía del ajuste.</summary>
    private static (DateTime Valor, AnomaliaEvento? Anomalia) Ajustar(DateTime t, DateTime inicio, DateTime? fin)
    {
        if (t < inicio)
        {
            return (inicio, AnomaliaEvento.AjustadoAlInicio);
        }

        if (fin is { } f && t > f)
        {
            return (f, AnomaliaEvento.AjustadoAlFin);
        }

        return (t, null);
    }

    /// <summary>Une los intervalos que se solapan o se tocan y descarta los de duración cero.</summary>
    private static List<IntervaloConexion> Unir(List<IntervaloConexion> brutos)
    {
        var ordenados = brutos
            .OrderBy(intervalo => intervalo.EntradaUtc)
            .ThenBy(intervalo => intervalo.SalidaUtc ?? DateTime.MaxValue)
            .ToList();

        var unidos = new List<IntervaloConexion>();
        foreach (var intervalo in ordenados)
        {
            if (unidos.Count > 0)
            {
                var actual = unidos[^1];
                if (actual.SalidaUtc is null || intervalo.EntradaUtc <= actual.SalidaUtc)
                {
                    DateTime? salida = actual.SalidaUtc is null || intervalo.SalidaUtc is null
                        ? null
                        : (intervalo.SalidaUtc > actual.SalidaUtc ? intervalo.SalidaUtc : actual.SalidaUtc);
                    unidos[^1] = actual with { SalidaUtc = salida };
                    continue;
                }
            }

            unidos.Add(intervalo);
        }

        unidos.RemoveAll(intervalo => intervalo.SalidaUtc is { } salida && salida == intervalo.EntradaUtc);
        return unidos;
    }
}
