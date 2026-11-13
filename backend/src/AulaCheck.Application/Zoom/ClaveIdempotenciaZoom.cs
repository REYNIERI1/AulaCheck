using System.Globalization;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Zoom;

/// <summary>
/// Clave de idempotencia de un evento de participante (regla 3 de la ingesta):
/// <c>{Proveedor}:{IdReunionExterna}:{IdParticipante}:{Ingreso|Salida}:{yyyyMMddTHHmmssZ}</c>, el mismo formato de
/// los datos demo existentes (p. ej. <c>ZoomSimulator:SIM-ZOOM-DEMO-PM1-S01:SIM-P-0001:Ingreso:20261109T140100Z</c>).
/// La resolución es de un segundo: dos eventos del mismo participante y tipo en el mismo segundo son el mismo evento.
/// </summary>
public static class ClaveIdempotenciaZoom
{
    /// <summary>Longitud máxima de la clave (columna <c>ClaveIdempotencia nvarchar(200)</c>).</summary>
    public const int LongitudMaxima = 200;

    private const string FormatoInstante = "yyyyMMdd'T'HHmmss'Z'";

    private const char Separador = ':';

    private const string MensajeSeparador = "Los componentes de la clave de idempotencia no pueden contener ':'.";

    /// <summary>Construye la clave.</summary>
    /// <param name="proveedor">Proveedor de la reunión (p. ej. <c>ZoomSimulator</c>).</param>
    /// <param name="idReunionExterna">Identificador externo de la reunión.</param>
    /// <param name="idParticipante">Identificador externo del participante.</param>
    /// <param name="tipo">Tipo de evento (<c>Ingreso</c> o <c>Salida</c>).</param>
    /// <param name="ocurridoEnUtc">Instante del evento. <see cref="DateTimeKind.Unspecified"/> se interpreta como UTC
    /// (así llegan los valores leídos de la base); <see cref="DateTimeKind.Local"/> se convierte a UTC.</param>
    /// <exception cref="ArgumentException">Si algún texto está vacío o contiene el separador <c>':'</c>, el tipo no está
    /// definido o la clave supera <see cref="LongitudMaxima"/> caracteres.</exception>
    public static string Crear(string proveedor, string idReunionExterna, string idParticipante, TipoEventoParticipante tipo, DateTime ocurridoEnUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(proveedor);
        ArgumentException.ThrowIfNullOrWhiteSpace(idReunionExterna);
        ArgumentException.ThrowIfNullOrWhiteSpace(idParticipante);
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentException("Tipo de evento no válido.", nameof(tipo));
        }

        // D7-1: ':' es el separador de la clave. Si un componente lo contuviera, dos combinaciones distintas
        // (p. ej. reunión "R:X" + participante "P" y reunión "R" + participante "X:P") darían la misma clave.
        if (proveedor.Contains(Separador, StringComparison.Ordinal))
        {
            throw new ArgumentException(MensajeSeparador, nameof(proveedor));
        }

        if (idReunionExterna.Contains(Separador, StringComparison.Ordinal))
        {
            throw new ArgumentException(MensajeSeparador, nameof(idReunionExterna));
        }

        if (idParticipante.Contains(Separador, StringComparison.Ordinal))
        {
            throw new ArgumentException(MensajeSeparador, nameof(idParticipante));
        }

        var instante = ComoUtc(ocurridoEnUtc).ToString(FormatoInstante, CultureInfo.InvariantCulture);
        var clave = string.Join(':', proveedor.Trim(), idReunionExterna.Trim(), idParticipante.Trim(), tipo.ToString(), instante);
        if (clave.Length > LongitudMaxima)
        {
            throw new ArgumentException($"La clave de idempotencia supera {LongitudMaxima} caracteres.", nameof(idParticipante));
        }

        return clave;
    }

    /// <summary>Indica si la clave de esos datos cabe en <see cref="LongitudMaxima"/> (para validar un lote antes de
    /// guardarlo, sin excepciones).</summary>
    public static bool Cabe(string proveedor, string idReunionExterna, string idParticipante, TipoEventoParticipante tipo)
        => proveedor.Trim().Length + idReunionExterna.Trim().Length + idParticipante.Trim().Length + tipo.ToString().Length
            + 4 /* separadores */ + 16 /* yyyyMMddTHHmmssZ */ <= LongitudMaxima;

    /// <summary>Convierte el tipo neutral del puerto en el tipo persistido (<c>Ingreso</c>/<c>Salida</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Si el tipo no está definido.</exception>
    public static TipoEventoParticipante ATipoParticipante(TipoEventoReunion tipo) => tipo switch
    {
        TipoEventoReunion.ParticipantJoined => TipoEventoParticipante.Ingreso,
        TipoEventoReunion.ParticipantLeft => TipoEventoParticipante.Salida,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de evento de reunión no válido."),
    };

    private static DateTime ComoUtc(DateTime valor) => valor.Kind switch
    {
        DateTimeKind.Utc => valor,
        DateTimeKind.Local => valor.ToUniversalTime(),
        _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc),
    };
}
