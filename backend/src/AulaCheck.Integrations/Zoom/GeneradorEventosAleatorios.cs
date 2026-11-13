using System.Globalization;
using AulaCheck.Application.Abstractions.Integrations;

namespace AulaCheck.Integrations.Zoom;

/// <summary>
/// Generador aleatorio REPRODUCIBLE de eventos simulados: con la misma semilla y el mismo contexto produce exactamente
/// los mismos eventos (usa <c>new Random(semilla)</c>, cuyo algoritmo con semilla es estable).
/// <list type="bullet">
/// <item>Invitados (no identificados) = <c>round(Participantes × PorcentajeNoIdentificados / 100)</c>; el resto se
/// toma, sin repetir, de los matriculados. Si no hay suficientes matriculados se generan menos participantes (nunca se
/// inventan identidades de estudiantes).</item>
/// <item>Cada participante tiene un perfil de llegada (puntual 70 %, tarde 20 %, muy tarde 10 %), de salida (al final
/// 65 %, temprana 20 %, sin salida 15 %) y de 0 a <c>ReconexionesMaximas</c> reconexiones.</item>
/// <item>Todos los instantes son <c>InicioReal + s</c> segundos, con <c>0 ≤ s ≤ ⌊FinEfectivo − InicioReal⌋</c>:
/// siempre dentro de <c>[InicioReal, FinEfectivo]</c>. Los instantes de un mismo participante son distintos.</item>
/// <item>Como máximo <see cref="MaximoEventos"/> eventos: las reconexiones se recortan para respetarlo.</item>
/// <item>Salida en orden cronológico (en el mismo instante, salidas antes que ingresos; luego por participante).</item>
/// </list>
/// </summary>
internal static class GeneradorEventosAleatorios
{
    public const int MinParticipantes = 1;
    public const int MaxParticipantes = 60;
    public const int MaxPorcentajeNoIdentificados = 50;
    public const int MaxReconexiones = 5;
    public const int MaximoEventos = 500;

    private static readonly string[] PrefijosInvitado = ["Invitado", "Oyente", "Dispositivo", "Visitante"];

    public static void ValidarParametros(ParametrosGeneracion p)
    {
        if (p.Participantes is < MinParticipantes or > MaxParticipantes)
        {
            throw Invalido($"'participantes' debe estar entre {MinParticipantes} y {MaxParticipantes}.");
        }

        if (p.PorcentajeNoIdentificados is < 0 or > MaxPorcentajeNoIdentificados)
        {
            throw Invalido($"'porcentajeNoIdentificados' debe estar entre 0 y {MaxPorcentajeNoIdentificados}.");
        }

        if (p.ReconexionesMaximas is < 0 or > MaxReconexiones)
        {
            throw Invalido($"'reconexionesMaximas' debe estar entre 0 y {MaxReconexiones}.");
        }
    }

    public static IReadOnlyList<EventoReunionExterno> Generar(
        ParametrosGeneracion p, DateTime inicioUtc, DateTime finUtc, IReadOnlyList<ParticipanteConocido> matriculados)
    {
        ValidarParametros(p);
        var rng = new Random(p.Semilla);
        var duracion = (long)Math.Floor((finUtc - inicioUtc).TotalSeconds);
        if (duracion < 0)
        {
            duracion = 0;
        }

        var invitados = (int)Math.Round(p.Participantes * p.PorcentajeNoIdentificados / 100d, MidpointRounding.AwayFromZero);
        var conocidos = Math.Min(p.Participantes - invitados, matriculados.Count);

        // Selección sin repetición de los matriculados (Fisher-Yates parcial).
        var indices = Enumerable.Range(0, matriculados.Count).ToArray();
        var identidades = new List<(string Nombre, string? Email)>(conocidos + invitados);
        for (var i = 0; i < conocidos; i++)
        {
            var j = rng.Next(i, indices.Length);
            (indices[i], indices[j]) = (indices[j], indices[i]);
            var m = matriculados[indices[i]];
            identidades.Add((m.NombreCompleto, m.EmailInstitucional));
        }

        // Invitados ficticios: correo @invitado.zoom.test o sin correo (30 %).
        for (var k = 1; k <= invitados; k++)
        {
            var prefijo = PrefijosInvitado[rng.Next(PrefijosInvitado.Length)];
            var numero = k.ToString("00", CultureInfo.InvariantCulture);
            string? email = rng.Next(100) < 30 ? null : $"invitado{numero}{InterpreteEscenarioZoom.DominioInvitados}";
            identidades.Add(($"{prefijo} {numero}", email));
        }

        var prefijoId = "SIM-R" + unchecked((uint)p.Semilla).ToString("X8", CultureInfo.InvariantCulture) + "-";
        var eventos = new List<EventoReunionExterno>();
        var presupuesto = MaximoEventos;

        for (var idx = 0; idx < identidades.Count; idx++)
        {
            var restantesDespues = identidades.Count - idx - 1;
            var disponibles = presupuesto - (2 * restantesDespues);
            var (nombre, email) = identidades[idx];
            var id = prefijoId + (idx + 1).ToString("00", CultureInfo.InvariantCulture);

            var instantes = Linea(rng, duracion, p.ReconexionesMaximas, disponibles);
            for (var e = 0; e < instantes.Count; e++)
            {
                // Par: ingreso; impar: salida.
                var tipo = e % 2 == 0 ? TipoEventoReunion.ParticipantJoined : TipoEventoReunion.ParticipantLeft;
                eventos.Add(new EventoReunionExterno(tipo, id, nombre, email, inicioUtc.AddSeconds(instantes[e])));
            }

            presupuesto -= instantes.Count;
        }

        return eventos
            .OrderBy(e => e.OcurridoEnUtc)
            .ThenBy(e => e.Tipo == TipoEventoReunion.ParticipantLeft ? 0 : 1)
            .ThenBy(e => e.IdParticipante, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Línea de tiempo de un participante: segundos estrictamente crecientes en <c>[0, duracion]</c>, alternando
    /// ingreso, salida, ingreso... (si la cantidad es impar, termina conectado).
    /// </summary>
    private static List<long> Linea(Random rng, long duracion, int reconexionesMaximas, int disponibles)
    {
        // Llegada.
        var perfilLlegada = rng.Next(100);
        long entrada = perfilLlegada switch
        {
            < 70 => Entre(rng, 0, duracion * 5 / 100),
            < 90 => Entre(rng, duracion * 10 / 100, duracion * 50 / 100),
            _ => Entre(rng, duracion * 50 / 100, duracion * 80 / 100),
        };

        // Salida (null: sigue conectado al finalizar).
        var perfilSalida = rng.Next(100);
        long? salida = perfilSalida switch
        {
            < 15 => null,
            < 35 => Entre(rng, entrada + ((duracion - entrada) * 30 / 100), entrada + ((duracion - entrada) * 80 / 100)),
            _ => Entre(rng, duracion - (duracion * 3 / 100), duracion),
        };

        if (salida is long s && s <= entrada)
        {
            salida = null; // Sin margen para salir después de entrar.
        }

        var reconexiones = rng.Next(0, reconexionesMaximas + 1);

        // Presupuesto de eventos: 1 ingreso + (salida ? 1 : 0) + 2 por reconexión.
        var eventosBase = salida is null ? 1 : 2;
        reconexiones = Math.Min(reconexiones, Math.Max(0, (disponibles - eventosBase) / 2));

        // Puntos interiores distintos en (entrada, limite): limite exclusivo = salida, o duracion + 1 si no sale.
        var limiteExclusivo = salida ?? (duracion + 1);
        var interiores = limiteExclusivo - entrada - 1;
        reconexiones = (int)Math.Min(reconexiones, Math.Max(0, interiores / 2));

        var puntos = new SortedSet<long>();
        while (puntos.Count < 2 * reconexiones)
        {
            puntos.Add(rng.NextInt64(entrada + 1, limiteExclusivo));
        }

        var linea = new List<long>(1 + puntos.Count + 1) { entrada };
        linea.AddRange(puntos);
        if (salida is long fin)
        {
            linea.Add(fin);
        }

        return linea;
    }

    /// <summary>Entero uniforme en <c>[min, max]</c> (si <c>max &lt; min</c>, devuelve <c>min</c>).</summary>
    private static long Entre(Random rng, long min, long max) => max <= min ? min : rng.NextInt64(min, max + 1);

    private static ProveedorReunionException Invalido(string detalle)
        => new ProveedorReunionException(ProveedorReunionException.ParametrosInvalidos,
            "Parámetros del generador del simulador de Zoom fuera de los límites: " + detalle);
}
