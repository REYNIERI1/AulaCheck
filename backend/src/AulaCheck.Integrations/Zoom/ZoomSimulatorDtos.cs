using System.Text.Json.Serialization;

namespace AulaCheck.Integrations.Zoom;

// DTOs internos con el formato "tipo Zoom" de los escenarios JSON SIMULADOS (simulators/data/zoom/README.md).
// Se inspiran en los webhooks meeting.participant_joined / meeting.participant_left, simplificados: el instante es un
// desfase en minutos (offset_minutes) y no una fecha. Solo los conoce SimulatedZoomProvider; el motor de ingesta
// trabaja con los tipos neutrales del puerto. Todas las propiedades son anulables: la obligatoriedad se comprueba al
// interpretar el escenario, con un mensaje de error seguro.

internal sealed class EscenarioZoomDto
{
    [JsonPropertyName("simulado")]
    public bool? Simulado { get; set; }

    [JsonPropertyName("proveedor")]
    public string? Proveedor { get; set; }

    [JsonPropertyName("nombre")]
    public string? Nombre { get; set; }

    [JsonPropertyName("descripcion")]
    public string? Descripcion { get; set; }

    [JsonPropertyName("duracionNominalMinutos")]
    public int? DuracionNominalMinutos { get; set; }

    [JsonPropertyName("eventos")]
    public List<EventoZoomDto?>? Eventos { get; set; }
}

internal sealed class EventoZoomDto
{
    [JsonPropertyName("event")]
    public string? Event { get; set; }

    [JsonPropertyName("payload")]
    public PayloadZoomDto? Payload { get; set; }
}

internal sealed class PayloadZoomDto
{
    [JsonPropertyName("participant")]
    public ParticipanteZoomDto? Participant { get; set; }

    [JsonPropertyName("offset_minutes")]
    public double? OffsetMinutes { get; set; }
}

internal sealed class ParticipanteZoomDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("user_name")]
    public string? UserName { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }
}
