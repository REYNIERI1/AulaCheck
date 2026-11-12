using System.Globalization;
using System.Text;
using AulaCheck.Application.Abstractions.Persistence;

namespace AulaCheck.Application.Sesiones;

/// <summary>Conflicto entre un horario solicitado y una sesión existente.</summary>
/// <param name="Solicitado">Horario solicitado.</param>
/// <param name="Existente">Sesión existente con la que se solapa.</param>
public sealed record ConflictoHorario(IntervaloUtc Solicitado, HorarioSesion Existente);

/// <summary>Búsqueda pura de solapamientos (intervalos semiabiertos <c>[inicio, fin)</c>) y su mensaje.</summary>
public static class ConflictosHorario
{
    /// <summary>Máximo de conflictos que se enumeran en el <c>detail</c>.</summary>
    public const int MaxEnDetalle = 20;

    /// <summary>Todos los pares (solicitado, existente) que se solapan, en orden cronológico.</summary>
    public static IReadOnlyList<ConflictoHorario> Buscar(IEnumerable<IntervaloUtc> solicitados, IEnumerable<HorarioSesion> existentes)
    {
        ArgumentNullException.ThrowIfNull(solicitados);
        ArgumentNullException.ThrowIfNull(existentes);

        var lista = existentes.OrderBy(e => e.InicioProgramadoUtc).ThenBy(e => e.Id).ToList();
        var conflictos = new List<ConflictoHorario>();
        foreach (var solicitado in solicitados.OrderBy(s => s.InicioUtc))
        {
            conflictos.AddRange(lista
                .Where(e => solicitado.SeSolapaCon(e.InicioProgramadoUtc, e.FinProgramadoUtc))
                .Select(e => new ConflictoHorario(solicitado, e)));
        }

        return conflictos;
    }

    /// <summary>
    /// Mensaje del 409 <c>CONFLICTO_HORARIO</c>: los Id y horarios en conflicto (hasta <see cref="MaxEnDetalle"/>),
    /// sin datos personales.
    /// </summary>
    /// <param name="conflictos">Conflictos encontrados (al menos uno).</param>
    /// <param name="incluirSolicitado">Si se indica el horario solicitado de cada conflicto (recurrencia).</param>
    public static string Mensaje(IReadOnlyList<ConflictoHorario> conflictos, bool incluirSolicitado)
    {
        ArgumentNullException.ThrowIfNull(conflictos);
        var texto = new StringBuilder("El horario se solapa con otras sesiones no canceladas del mismo docente: ");
        var partes = conflictos.Take(MaxEnDetalle).Select(c =>
        {
            var existente = string.Create(
                CultureInfo.InvariantCulture,
                $"sesión {c.Existente.Id} ({Fecha(c.Existente.InicioProgramadoUtc)} – {Fecha(c.Existente.FinProgramadoUtc)})");
            return incluirSolicitado
                ? string.Create(CultureInfo.InvariantCulture, $"{Fecha(c.Solicitado.InicioUtc)} – {Fecha(c.Solicitado.FinUtc)} con {existente}")
                : existente;
        });
        texto.Append(string.Join("; ", partes));
        if (conflictos.Count > MaxEnDetalle)
        {
            texto.Append(CultureInfo.InvariantCulture, $"; y {conflictos.Count - MaxEnDetalle} más");
        }

        texto.Append(". Consulte las sesiones antes de reintentar.");
        return texto.ToString();
    }

    private static string Fecha(DateTime fecha)
        => DateTime.SpecifyKind(fecha, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
