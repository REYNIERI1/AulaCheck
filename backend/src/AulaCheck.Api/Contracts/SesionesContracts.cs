using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using AulaCheck.Api.Validacion;

namespace AulaCheck.Api.Contracts;

/// <summary>Asignatura dentro de <see cref="SesionResponse"/>.</summary>
public sealed record AsignaturaSesionResponse(int Id, string Codigo, string Nombre, string Seccion, string Periodo);

/// <summary>
/// <c>SesionDto</c>. Instantes en UTC (ISO 8601 con <c>Z</c>). <c>Estado</c>: <c>Programada</c>, <c>EnCurso</c>,
/// <c>Finalizada</c>, <c>Procesada</c> o <c>Cancelada</c>. No contiene datos personales.
/// </summary>
public sealed record SesionResponse(
    int Id,
    AsignaturaSesionResponse Asignatura,
    string Titulo,
    DateTime InicioProgramadoUtc,
    DateTime FinProgramadoUtc,
    DateTime? InicioRealUtc,
    DateTime? FinRealUtc,
    string Estado,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    bool ParametrosPersonalizados,
    Guid? SerieId);

/// <summary>Respuesta de la programación recurrente: <c>{ serieId, total, sesiones }</c>.</summary>
public sealed record SerieSesionesResponse(Guid SerieId, int Total, IReadOnlyList<SesionResponse> Sesiones);

/// <summary>Usuario de una entrada de auditoría (sin correo ni datos sensibles).</summary>
public sealed record UsuarioAuditoriaResponse(int Id, string NombreCompleto, string Rol)
{
    /// <summary>Representación segura para logs: nombre enmascarado.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Rol = ").Append(Rol);
        return true;
    }
}

/// <summary>
/// <c>AuditoriaSesionDto</c>. <c>Accion</c>: <c>Creada</c>, <c>Modificada</c>, <c>Iniciada</c>, <c>Finalizada</c>,
/// <c>Cancelada</c>, <c>ParticipanteVinculado</c> (Fase 7), <c>AsistenciaProcesada</c> o <c>AsistenciaRecalculada</c> (Fase 8). <c>Detalle</c> es un objeto JSON (o <c>null</c>).
/// </summary>
public sealed record AuditoriaSesionResponse(
    long Id,
    int SesionId,
    string Accion,
    UsuarioAuditoriaResponse Usuario,
    DateTime FechaUtc,
    JsonElement? Detalle)
{
    /// <summary>Representación segura para logs: nombre enmascarado y sin el detalle (puede llevar un motivo libre).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", SesionId = ").Append(DatosEnmascarados.Numero(SesionId))
            .Append(", Accion = ").Append(Accion)
            .Append(", Usuario = ").Append(Usuario)
            .Append(", FechaUtc = ").Append(DatosEnmascarados.Fecha(FechaUtc))
            .Append(", Detalle = ").Append(Detalle is null ? "null" : "[omitido]");
        return true;
    }
}

/// <summary><c>ParametrosAsistenciaDto</c>.</summary>
public sealed record ParametrosAsistenciaResponse(int ToleranciaMinutosPredeterminada, decimal PorcentajeMinimoPredeterminado);

/// <summary>
/// Cuerpo de <c>POST /api/asignaturas/{id}/sesiones</c> y de <c>PUT /api/sesiones/{id}</c>. Los instantes deben
/// incluir zona (<c>Z</c> o un desfase); se guardan en UTC. En el <c>PUT</c>, <c>null</c> en un parámetro copia el
/// predeterminado vigente de la asignatura.
/// </summary>
public sealed record SesionRequest
{
    /// <summary>Título (máx. 150).</summary>
    [Required(ErrorMessage = "El título es obligatorio.")]
    [MaxLength(150, ErrorMessage = "El título no puede superar 150 caracteres.")]
    public string? Titulo { get; init; }

    /// <summary>Inicio programado (ISO 8601 con zona).</summary>
    [Required(ErrorMessage = "El inicio programado es obligatorio.")]
    [ConZonaHoraria]
    public DateTime? InicioProgramadoUtc { get; init; }

    /// <summary>Fin programado (ISO 8601 con zona). Duración de 15 a 480 minutos.</summary>
    [Required(ErrorMessage = "El fin programado es obligatorio.")]
    [ConZonaHoraria]
    public DateTime? FinProgramadoUtc { get; init; }

    /// <summary>Tolerancia de llegada (0 a 60), o <c>null</c> para usar la predeterminada de la asignatura.</summary>
    [Range(0, 60, ErrorMessage = "La tolerancia debe estar entre 0 y 60 minutos.")]
    public int? ToleranciaMinutos { get; init; }

    /// <summary>Porcentaje mínimo (0 a 100, hasta 2 decimales), o <c>null</c> para usar el predeterminado de la asignatura.</summary>
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "El porcentaje mínimo debe estar entre 0 y 100.")]
    public decimal? PorcentajeMinimo { get; init; }
}

/// <summary>Cuerpo de <c>POST /api/asignaturas/{id}/sesiones/recurrentes</c> (hora local de la zona académica).</summary>
public sealed record RecurrenciaRequest
{
    /// <summary>Patrón de <see cref="HoraInicio"/> (<c>HH:mm</c>, de 00:00 a 23:59).</summary>
    public const string PatronHora = "^([01][0-9]|2[0-3]):[0-5][0-9]$";

    /// <summary>Título de todas las sesiones (máx. 150).</summary>
    [Required(ErrorMessage = "El título es obligatorio.")]
    [MaxLength(150, ErrorMessage = "El título no puede superar 150 caracteres.")]
    public string? Titulo { get; init; }

    /// <summary>Primera fecha (<c>yyyy-MM-dd</c>, incluida).</summary>
    [Required(ErrorMessage = "La fecha de inicio es obligatoria.")]
    public DateOnly? FechaInicio { get; init; }

    /// <summary>Última fecha (<c>yyyy-MM-dd</c>, incluida). El rango cubre como máximo 183 días.</summary>
    [Required(ErrorMessage = "La fecha de fin es obligatoria.")]
    public DateOnly? FechaFin { get; init; }

    /// <summary>Días de la semana, sin repetidos: <c>Lunes</c>, <c>Martes</c>, <c>Miercoles</c>, <c>Jueves</c>, <c>Viernes</c>, <c>Sabado</c>, <c>Domingo</c>.</summary>
    [Required(ErrorMessage = "Los días de la semana son obligatorios.")]
    public IReadOnlyList<string>? DiasSemana { get; init; }

    /// <summary>Hora local de inicio (<c>HH:mm</c>).</summary>
    [Required(ErrorMessage = "La hora de inicio es obligatoria.")]
    [RegularExpression(PatronHora, ErrorMessage = "La hora de inicio debe tener el formato HH:mm (00:00 a 23:59).")]
    public string? HoraInicio { get; init; }

    /// <summary>Duración de cada sesión (15 a 480 minutos).</summary>
    [Required(ErrorMessage = "La duración es obligatoria.")]
    [Range(15, 480, ErrorMessage = "La duración debe estar entre 15 y 480 minutos.")]
    public int? DuracionMinutos { get; init; }

    /// <summary>Tolerancia (0 a 60), o <c>null</c> para usar la predeterminada de la asignatura.</summary>
    [Range(0, 60, ErrorMessage = "La tolerancia debe estar entre 0 y 60 minutos.")]
    public int? ToleranciaMinutos { get; init; }

    /// <summary>Porcentaje mínimo (0 a 100), o <c>null</c> para usar el predeterminado de la asignatura.</summary>
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "El porcentaje mínimo debe estar entre 0 y 100.")]
    public decimal? PorcentajeMinimo { get; init; }
}

/// <summary>Cuerpo opcional de <c>POST /api/sesiones/{id}/cancelar</c>.</summary>
public sealed record CancelarSesionRequest
{
    /// <summary>Motivo (opcional, máx. 500). Se guarda en la auditoría.</summary>
    [MaxLength(500, ErrorMessage = "El motivo no puede superar 500 caracteres.")]
    public string? Motivo { get; init; }

    /// <summary>Representación segura para logs: el motivo es texto libre y se enmascara.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Motivo = ").Append(Motivo is null ? "null" : DatosEnmascarados.Texto(Motivo));
        return true;
    }
}

/// <summary>Cuerpo de <c>PUT /api/asignaturas/{id}/parametros-asistencia</c> (ambos obligatorios).</summary>
public sealed record ParametrosAsistenciaRequest
{
    /// <summary>Tolerancia predeterminada (0 a 60).</summary>
    [Required(ErrorMessage = "La tolerancia predeterminada es obligatoria.")]
    [Range(0, 60, ErrorMessage = "La tolerancia predeterminada debe estar entre 0 y 60 minutos.")]
    public int? ToleranciaMinutosPredeterminada { get; init; }

    /// <summary>Porcentaje mínimo predeterminado (0 a 100, hasta 2 decimales).</summary>
    [Required(ErrorMessage = "El porcentaje mínimo predeterminado es obligatorio.")]
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "El porcentaje mínimo predeterminado debe estar entre 0 y 100.")]
    public decimal? PorcentajeMinimoPredeterminado { get; init; }
}
