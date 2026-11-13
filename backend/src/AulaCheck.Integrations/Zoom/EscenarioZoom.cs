using System.Globalization;
using System.Text.RegularExpressions;
using AulaCheck.Application.Abstractions.Integrations;

namespace AulaCheck.Integrations.Zoom;

/// <summary>Escenario ya validado (formato tipo Zoom interpretado).</summary>
internal sealed record EscenarioZoom(string Nombre, string Descripcion, int DuracionNominalMinutos, IReadOnlyList<EventoEscenarioZoom> Eventos)
{
    /// <summary>Número de participantes distintos (por <c>id</c>).</summary>
    public int Participantes => Eventos.Select(e => e.IdParticipante).Distinct(StringComparer.Ordinal).Count();
}

/// <summary>
/// Evento de un escenario. El nombre y el correo son un literal o un marcador <c>{matriculado:N}</c> (N &gt;= 1).
/// </summary>
internal sealed record EventoEscenarioZoom(
    TipoEventoReunion Tipo,
    string IdParticipante,
    string? NombreLiteral,
    int? MarcadorNombre,
    string? EmailLiteral,
    int? MarcadorEmail,
    double DesfaseMinutos)
{
    /// <summary>Índice (1..N) del matriculado que necesita, o <c>null</c> si no usa marcadores.</summary>
    public int? Marcador => MarcadorNombre ?? MarcadorEmail;
}

/// <summary>Interpretación y validación del formato tipo Zoom de un escenario.</summary>
internal static partial class InterpreteEscenarioZoom
{
    public const string EventoIngreso = "meeting.participant_joined";
    public const string EventoSalida = "meeting.participant_left";
    public const string DominioInvitados = "@invitado.zoom.test";
    public const int MaximoEventos = 500;
    public const int MaximaDuracionNominal = 1440;
    public const double MaximoDesfaseAbsoluto = 1440;
    public const int LongitudMaximaTexto = 100;
    public const int LongitudMaximaDescripcion = 300;
    public const int MaximoMarcador = 999;

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    internal static partial Regex IdParticipanteRegex();

    [GeneratedRegex(@"^\{matriculado:([1-9][0-9]{0,2})\}$", RegexOptions.CultureInvariant)]
    private static partial Regex MarcadorRegex();

    [GeneratedRegex(@"^[A-Za-z0-9._%+-]{1,64}@invitado\.zoom\.test$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EmailInvitadoRegex();

    /// <summary>Valida el DTO y lo convierte; lanza <see cref="ProveedorReunionException"/> (FORMATO_INVALIDO).</summary>
    public static EscenarioZoom Interpretar(EscenarioZoomDto dto, string nombreEsperado, string archivo)
    {
        if (dto.Simulado != true || !string.Equals(dto.Proveedor, SimulatedZoomProvider.NombreProveedor, StringComparison.Ordinal))
        {
            throw Formato(archivo, null, $"debe declarar \"simulado\": true y \"proveedor\": \"{SimulatedZoomProvider.NombreProveedor}\"");
        }

        if (!string.Equals(dto.Nombre, nombreEsperado, StringComparison.Ordinal))
        {
            throw Formato(archivo, null, "el campo 'nombre' debe coincidir con el nombre del archivo");
        }

        var descripcion = dto.Descripcion?.Trim();
        if (string.IsNullOrEmpty(descripcion) || descripcion.Length > LongitudMaximaDescripcion)
        {
            throw Formato(archivo, null, $"el campo 'descripcion' es obligatorio (hasta {LongitudMaximaDescripcion} caracteres)");
        }

        if (dto.DuracionNominalMinutos is not (>= 1 and <= MaximaDuracionNominal))
        {
            throw Formato(archivo, null, $"el campo 'duracionNominalMinutos' debe estar entre 1 y {MaximaDuracionNominal}");
        }

        if (dto.Eventos is null || dto.Eventos.Count == 0 || dto.Eventos.Count > MaximoEventos)
        {
            throw Formato(archivo, null, $"el campo 'eventos' debe tener entre 1 y {MaximoEventos} elementos");
        }

        var eventos = new List<EventoEscenarioZoom>(dto.Eventos.Count);
        for (var i = 0; i < dto.Eventos.Count; i++)
        {
            eventos.Add(InterpretarEvento(dto.Eventos[i], archivo, i));
        }

        return new EscenarioZoom(nombreEsperado, descripcion, dto.DuracionNominalMinutos.Value, eventos);
    }

    private static EventoEscenarioZoom InterpretarEvento(EventoZoomDto? dto, string archivo, int i)
    {
        if (dto is null)
        {
            throw Formato(archivo, i, "el evento es null");
        }

        var tipo = dto.Event switch
        {
            EventoIngreso => TipoEventoReunion.ParticipantJoined,
            EventoSalida => TipoEventoReunion.ParticipantLeft,
            _ => throw Formato(archivo, i, $"'event' debe ser '{EventoIngreso}' o '{EventoSalida}'"),
        };

        var payload = dto.Payload ?? throw Formato(archivo, i, "falta 'payload'");
        var participante = payload.Participant ?? throw Formato(archivo, i, "falta 'payload.participant'");

        if (participante.Id is null || !IdParticipanteRegex().IsMatch(participante.Id))
        {
            throw Formato(archivo, i, "'payload.participant.id' debe cumplir [A-Za-z0-9._-]{1,64}");
        }

        // Nombre: marcador o literal.
        string? nombreLiteral = null;
        var marcadorNombre = LeerMarcador(participante.UserName, archivo, i, "user_name");
        if (marcadorNombre is null)
        {
            var nombre = participante.UserName?.Trim();
            if (string.IsNullOrEmpty(nombre) || nombre.Length > LongitudMaximaTexto)
            {
                throw Formato(archivo, i, $"'payload.participant.user_name' es obligatorio (hasta {LongitudMaximaTexto} caracteres)");
            }

            nombreLiteral = nombre;
        }

        // Correo: null, marcador o literal ficticio @invitado.zoom.test (nunca datos personales en el escenario).
        string? emailLiteral = null;
        var marcadorEmail = LeerMarcador(participante.Email, archivo, i, "email");
        if (marcadorEmail is null && participante.Email is not null)
        {
            var email = participante.Email.Trim();
            if (email.Length > LongitudMaximaTexto || !EmailInvitadoRegex().IsMatch(email))
            {
                throw Formato(archivo, i, $"'payload.participant.email' debe ser null, un marcador {{matriculado:N}} o un correo ficticio {DominioInvitados}");
            }

            emailLiteral = email;
        }

        if (marcadorNombre is not null && marcadorEmail is not null && marcadorNombre != marcadorEmail)
        {
            throw Formato(archivo, i, "'user_name' y 'email' usan marcadores de matriculados distintos");
        }

        var desfase = payload.OffsetMinutes;
        if (desfase is null || !double.IsFinite(desfase.Value) || Math.Abs(desfase.Value) > MaximoDesfaseAbsoluto)
        {
            throw Formato(archivo, i, $"'payload.offset_minutes' es obligatorio y debe estar entre -{MaximoDesfaseAbsoluto} y {MaximoDesfaseAbsoluto}");
        }

        return new EventoEscenarioZoom(tipo, participante.Id, nombreLiteral, marcadorNombre, emailLiteral, marcadorEmail, desfase.Value);
    }

    /// <summary>Devuelve N si el valor es <c>{matriculado:N}</c>; <c>null</c> si no es un marcador. Un texto que
    /// empieza por <c>{</c> y no es un marcador válido es un error de formato.</summary>
    private static int? LeerMarcador(string? valor, string archivo, int i, string campo)
    {
        if (valor is null)
        {
            return null;
        }

        var recortado = valor.Trim();
        var coincidencia = MarcadorRegex().Match(recortado);
        if (coincidencia.Success)
        {
            return int.Parse(coincidencia.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        }

        if (recortado.StartsWith('{'))
        {
            throw Formato(archivo, i, $"'payload.participant.{campo}' tiene un marcador no válido (use {{matriculado:N}}, N de 1 a {MaximoMarcador})");
        }

        return null;
    }

    private static ProveedorReunionException Formato(string archivo, int? elemento, string detalle)
    {
        var donde = elemento is int e ? $" (evento {e})" : string.Empty;
        return new ProveedorReunionException(ProveedorReunionException.FormatoInvalido,
            $"El escenario '{archivo}' del simulador de Zoom no tiene el formato esperado{donde}: {detalle}.");
    }
}
