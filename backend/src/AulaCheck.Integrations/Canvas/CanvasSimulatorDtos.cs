using System.Text.Json.Serialization;

namespace AulaCheck.Integrations.Canvas;

// DTOs internos con el formato "tipo Canvas" de los archivos JSON SIMULADOS (simulators/data/canvas/README.md).
// Solo los conoce SimulatedCanvasProvider; el motor de sincronización trabaja con los tipos neutrales del puerto.
// Todas las propiedades son anulables: la obligatoriedad se comprueba al mapear, con un mensaje de error seguro.

internal sealed class ManifestDto
{
    [JsonPropertyName("simulado")]
    public bool? Simulado { get; set; }

    [JsonPropertyName("proveedor")]
    public string? Proveedor { get; set; }

    [JsonPropertyName("periodo")]
    public string? Periodo { get; set; }

    [JsonPropertyName("generadoEnUtc")]
    public string? GeneradoEnUtc { get; set; }

    [JsonPropertyName("completo")]
    public bool? Completo { get; set; }

    [JsonPropertyName("totales")]
    public TotalesDto? Totales { get; set; }
}

internal sealed class TotalesDto
{
    [JsonPropertyName("cursos")]
    public int? Cursos { get; set; }

    [JsonPropertyName("estudiantes")]
    public int? Estudiantes { get; set; }

    [JsonPropertyName("inscripciones")]
    public int? Inscripciones { get; set; }
}

internal sealed class CourseDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("course_code")]
    public string? CourseCode { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("section")]
    public string? Section { get; set; }

    [JsonPropertyName("term")]
    public string? Term { get; set; }

    [JsonPropertyName("teacher_email")]
    public string? TeacherEmail { get; set; }
}

internal sealed class UserDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("sis_user_id")]
    public string? SisUserId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("login_id")]
    public string? LoginId { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }
}

internal sealed class EnrollmentDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("course_id")]
    public string? CourseId { get; set; }

    [JsonPropertyName("user_id")]
    public string? UserId { get; set; }

    [JsonPropertyName("enrollment_state")]
    public string? EnrollmentState { get; set; }
}
