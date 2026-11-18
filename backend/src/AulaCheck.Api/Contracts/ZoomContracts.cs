using System.ComponentModel.DataAnnotations;
using System.Text;
using AulaCheck.Api.Validacion;
using AulaCheck.Application.Zoom;

namespace AulaCheck.Api.Contracts;

/// <summary>
/// <c>ReunionDto</c>. <c>Simulada</c> es <c>true</c> salvo en las reuniones reales de Jitsi (<c>JitsiJaaS</c>); la fuente predeterminada es un simulador (<c>ZoomSimulator</c>),
/// no existe ninguna conexión real con Zoom.
/// </summary>
public sealed record ReunionResponse(int Id, int SesionId, string Proveedor, string IdReunionExterna, DateTime CreadaEnUtc, int Eventos, bool Simulada);

/// <summary>Cuerpo opcional de <c>POST /api/sesiones/{id}/reunion</c>.</summary>
public sealed record CrearReunionRequest
{
    /// <summary>
    /// Identificador externo (<c>[A-Za-z0-9._-]{1,64}</c>). Si se omite, se genera <c>SIM-ZOOM-S{sesionId}-{8 hex}</c>.
    /// </summary>
    [RegularExpression(CodigosZoom.PatronIdExterno, ErrorMessage = "El identificador de la reunión debe tener de 1 a 64 caracteres: letras sin tilde, dígitos, punto, guion bajo o guion (sin dos puntos).")]
    public string? IdReunionExterna { get; init; }
}

/// <summary><c>EscenarioDto</c>: escenario disponible en el simulador.</summary>
public sealed record EscenarioResponse(string Nombre, string Descripcion, int DuracionNominalMinutos, int Participantes, int Eventos);

/// <summary>Cuerpo opcional de <c>POST /api/sesiones/{id}/simulador/zoom/escenarios/{nombre}</c>.</summary>
public sealed record EjecutarEscenarioRequest
{
    /// <summary>
    /// <c>Escalado</c> (por defecto: la forma del escenario se ajusta a la duración real de la sesión) o <c>Real</c>
    /// (los desfases son minutos reales desde el inicio).
    /// </summary>
    [RegularExpression(MapeoZoomPatrones.PatronModo, ErrorMessage = "El modo debe ser 'Escalado' o 'Real'.")]
    public string? Modo { get; init; }
}

/// <summary>Cuerpo de <c>POST /api/sesiones/{id}/simulador/zoom/aleatorio</c> (reproducible: misma semilla, mismos eventos).</summary>
public sealed record AleatorioRequest
{
    /// <summary>Semilla del generador.</summary>
    [Required(ErrorMessage = "La semilla es obligatoria.")]
    public int? Semilla { get; init; }

    /// <summary>Participantes (1 a 60).</summary>
    [Required(ErrorMessage = "El número de participantes es obligatorio.")]
    [Range(1, 60, ErrorMessage = "Los participantes deben estar entre 1 y 60.")]
    public int? Participantes { get; init; }

    /// <summary>Porcentaje de participantes no identificados (0 a 50).</summary>
    [Required(ErrorMessage = "El porcentaje de no identificados es obligatorio.")]
    [Range(0, 50, ErrorMessage = "El porcentaje de no identificados debe estar entre 0 y 50.")]
    public int? PorcentajeNoIdentificados { get; init; }

    /// <summary>Reconexiones máximas por participante (0 a 5).</summary>
    [Required(ErrorMessage = "Las reconexiones máximas son obligatorias.")]
    [Range(0, 5, ErrorMessage = "Las reconexiones máximas deben estar entre 0 y 5.")]
    public int? ReconexionesMaximas { get; init; }

    /// <summary><c>Escalado</c> (por defecto) o <c>Real</c>.</summary>
    [RegularExpression(MapeoZoomPatrones.PatronModo, ErrorMessage = "El modo debe ser 'Escalado' o 'Real'.")]
    public string? Modo { get; init; }
}

/// <summary>
/// Cuerpo de <c>POST /api/integraciones/zoom/eventos</c> (máximo 256 KB y 500 eventos). Hoy el único proveedor es
/// <c>ZoomSimulator</c>.
/// </summary>
public sealed record IngestaEventosRequest
{
    /// <summary>Proveedor de la reunión (p. ej. <c>ZoomSimulator</c>).</summary>
    [Required(ErrorMessage = "El proveedor es obligatorio.")]
    [MaxLength(CodigosZoom.MaxProveedor, ErrorMessage = "El proveedor no puede superar 30 caracteres.")]
    public string? Proveedor { get; init; }

    /// <summary>Identificador externo de la reunión (<c>[A-Za-z0-9._-]{1,64}</c>).</summary>
    [Required(ErrorMessage = "El identificador de la reunión es obligatorio.")]
    [RegularExpression(CodigosZoom.PatronIdExterno, ErrorMessage = "El identificador de la reunión debe tener de 1 a 64 caracteres: letras sin tilde, dígitos, punto, guion bajo o guion (sin dos puntos).")]
    public string? IdReunionExterna { get; init; }

    /// <summary>Eventos (1 a 500).</summary>
    [Required(ErrorMessage = "Los eventos son obligatorios.")]
    [MinLength(1, ErrorMessage = "El lote debe incluir al menos un evento.")]
    [MaxLength(CodigosZoom.MaxEventosPorLote, ErrorMessage = "El lote no puede superar 500 eventos.")]
    public IReadOnlyList<EventoIngestaRequest>? Eventos { get; init; }

    /// <summary>Representación segura para logs: nunca el cuerpo completo, solo cuántos eventos trae.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Proveedor = ").Append(Proveedor)
            .Append(", IdReunionExterna = ").Append(IdReunionExterna)
            .Append(", Eventos = ").Append(Eventos?.Count ?? 0);
        return true;
    }
}

/// <summary>Evento normalizado de la ingesta genérica.</summary>
public sealed record EventoIngestaRequest
{
    /// <summary><c>ParticipantJoined</c> (se guarda como <c>Ingreso</c>) o <c>ParticipantLeft</c> (<c>Salida</c>).</summary>
    [Required(ErrorMessage = "El tipo es obligatorio.")]
    [RegularExpression(MapeoZoomPatrones.PatronTipo, ErrorMessage = "El tipo debe ser 'ParticipantJoined' o 'ParticipantLeft'.")]
    public string? Tipo { get; init; }

    /// <summary>Identificador del participante en la reunión (<c>[A-Za-z0-9._-]{1,64}</c>).</summary>
    [Required(ErrorMessage = "El identificador del participante es obligatorio.")]
    [RegularExpression(CodigosZoom.PatronIdExterno, ErrorMessage = "El identificador del participante debe tener de 1 a 64 caracteres: letras sin tilde, dígitos, punto, guion bajo o guion (sin dos puntos).")]
    public string? IdParticipante { get; init; }

    /// <summary>Nombre mostrado (máx. 150).</summary>
    [Required(ErrorMessage = "El nombre mostrado es obligatorio.")]
    [MaxLength(CodigosZoom.MaxNombreMostrado, ErrorMessage = "El nombre mostrado no puede superar 150 caracteres.")]
    public string? NombreMostrado { get; init; }

    /// <summary>Correo (opcional, máx. 256).</summary>
    [MaxLength(CodigosZoom.MaxEmail, ErrorMessage = "El correo no puede superar 256 caracteres.")]
    public string? Email { get; init; }

    /// <summary>Instante del evento (ISO 8601 con zona).</summary>
    [Required(ErrorMessage = "La fecha del evento es obligatoria.")]
    [ConZonaHoraria]
    public DateTime? OcurridoEnUtc { get; init; }

    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Tipo = ").Append(Tipo)
            .Append(", IdParticipante = ").Append(IdParticipante)
            .Append(", NombreMostrado = ").Append(DatosEnmascarados.Texto(NombreMostrado))
            .Append(", Email = ").Append(Email is null ? "null" : DatosEnmascarados.Email(Email))
            .Append(", OcurridoEnUtc = ").Append(DatosEnmascarados.Fecha(OcurridoEnUtc));
        return true;
    }
}

/// <summary>Cuerpo de <c>POST /api/sesiones/{id}/participantes-no-identificados/{idParticipante}/vincular</c>.</summary>
public sealed record VincularParticipanteRequest
{
    /// <summary>Estudiante activo con matrícula Activa en la asignatura de la sesión.</summary>
    [Required(ErrorMessage = "El estudiante es obligatorio.")]
    [Range(1, int.MaxValue, ErrorMessage = "El estudiante debe ser un identificador mayor que cero.")]
    public int? EstudianteId { get; init; }
}

/// <summary>Anomalía de un evento (<c>codigo</c> en MAYÚSCULAS_CON_GUION).</summary>
public sealed record AnomaliaResponse(string Codigo, string IdParticipante, DateTime OcurridoEnUtc);

/// <summary>Cambios en las participaciones.</summary>
public sealed record ResumenParticipacionesResponse(int Creadas, int Actualizadas, int Eliminadas, int SinCambios);

/// <summary>
/// <c>IngestaResultadoDto</c>. <c>ParticipantesOmitidos</c> (adicional al contrato) indica cuántos participantes de un
/// escenario se omitieron por falta de matriculados activos (0 si no aplica).
/// </summary>
public sealed record IngestaResultadoResponse(
    int SesionId,
    int ReunionId,
    int Recibidos,
    int Nuevos,
    int Duplicados,
    int Aceptados,
    int Rechazados,
    IReadOnlyList<AnomaliaResponse> Anomalias,
    ResumenParticipacionesResponse Participaciones,
    int NoIdentificados,
    int ParticipantesOmitidos);

/// <summary>Intervalo de conexión.</summary>
public sealed record IntervaloResponse(long Id, DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary><c>ParticipacionEstudianteDto</c>. Los minutos son la suma bruta de los intervalos (cálculo real: Fase 8).</summary>
public sealed record ParticipacionEstudianteResponse(
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    IReadOnlyList<IntervaloResponse> Intervalos,
    int Reconexiones,
    decimal MinutosConectadoBruto)
{
    /// <summary>Representación segura para logs: número de cuenta y nombre enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(DatosEnmascarados.Numero(EstudianteId))
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Intervalos = ").Append(Intervalos?.Count ?? 0)
            .Append(", Reconexiones = ").Append(Reconexiones);
        return true;
    }
}

/// <summary><c>ParticipanteNoIdentificadoDto</c>. El correo solo se publica aquí, para poder vincular.</summary>
public sealed record ParticipanteNoIdentificadoResponse(string IdParticipanteExterno, string NombreMostrado, string? Email, int Eventos, DateTime PrimerEventoUtc)
{
    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("IdParticipanteExterno = ").Append(IdParticipanteExterno)
            .Append(", NombreMostrado = ").Append(DatosEnmascarados.Texto(NombreMostrado))
            .Append(", Email = ").Append(Email is null ? "null" : DatosEnmascarados.Email(Email))
            .Append(", Eventos = ").Append(Eventos);
        return true;
    }
}

/// <summary><c>EventoLineaTiempoDto</c> (sin correo). <c>Tipo</c>: <c>Ingreso</c>/<c>Salida</c>; <c>Resultado</c>: <c>Aceptado</c>/<c>Rechazado</c>.</summary>
public sealed record EventoLineaTiempoResponse(
    long Id,
    DateTime OcurridoEnUtc,
    DateTime RecibidoEnUtc,
    string Tipo,
    string IdParticipanteExterno,
    string NombreMostrado,
    int? EstudianteId,
    string Resultado,
    string? Anomalia)
{
    /// <summary>Representación segura para logs: nombre enmascarado.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", Tipo = ").Append(Tipo)
            .Append(", IdParticipanteExterno = ").Append(IdParticipanteExterno)
            .Append(", NombreMostrado = ").Append(DatosEnmascarados.Texto(NombreMostrado))
            .Append(", Resultado = ").Append(Resultado)
            .Append(", Anomalia = ").Append(Anomalia ?? "null");
        return true;
    }
}

/// <summary>Patrones de los campos enumerados de la Fase 7 (distinguen mayúsculas).</summary>
public static class MapeoZoomPatrones
{
    /// <summary>Modo de tiempo.</summary>
    public const string PatronModo = "^(Escalado|Real)$";

    /// <summary>Tipo de evento normalizado.</summary>
    public const string PatronTipo = "^(ParticipantJoined|ParticipantLeft)$";
}

/// <summary>Enlace de ingreso a la reunión real de una sesión (<c>url</c> lleva un JWT de vigencia corta: no registrarlo ni compartirlo).</summary>
public sealed record EnlaceReunionResponse(string Url, string Sala, bool Moderador, string Proveedor);

/// <summary>Sesión En curso del estudiante que tiene reunión real (para el botón «Unirme»).</summary>
public sealed record SesionEnCursoResponse(int SesionId, int AsignaturaId, string CodigoAsignatura, string NombreAsignatura, string Titulo, DateTime? InicioRealUtc);
