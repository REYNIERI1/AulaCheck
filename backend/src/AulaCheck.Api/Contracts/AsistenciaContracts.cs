using System.ComponentModel.DataAnnotations;
using System.Text;

namespace AulaCheck.Api.Contracts;

/// <summary>Explicación de una fila: <c>codigo</c> estable y <c>texto</c> en español con las cifras.</summary>
/// <param name="Codigo"><c>SIN_CONEXION</c>, <c>PORCENTAJE_INSUFICIENTE</c>, <c>LLEGADA_TARDIA</c>, <c>CUMPLE</c>, <c>SESION_SIN_DURACION</c> o <c>AJUSTE_MANUAL</c>.</param>
/// <param name="Texto">Texto derivado de los valores guardados (2 decimales).</param>
public sealed record ExplicacionResponse(string Codigo, string Texto);

/// <summary>
/// <c>AsistenciaDto</c>. <c>Estado</c>: <c>Presente</c>, <c>Tarde</c>, <c>Ausente</c> o <c>Justificado</c> (solo por
/// ajuste manual). Las métricas salen del horario real de la sesión y de las participaciones (datos simulados).
/// </summary>
public sealed record AsistenciaResponse(
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    string Estado,
    DateTime? PrimeraEntradaUtc,
    DateTime? UltimaSalidaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion,
    int NumeroReconexiones,
    bool EsAjusteManual,
    DateTime CalculadoEnUtc,
    ExplicacionResponse Explicacion)
{
    /// <summary>Representación segura para logs: número de cuenta y nombre enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(EstudianteId)
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Estado = ").Append(Estado);
        return true;
    }
}

/// <summary><c>ResumenAsistenciaDto</c>. Porcentajes con 2 decimales; con total 0, ambos son 0.</summary>
public sealed record ResumenAsistenciaResponse(
    int SesionId,
    string EstadoSesion,
    decimal DuracionRealMinutos,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    int Total,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    decimal PorcentajeAsistenciaConJustificados);

/// <summary>Respuesta de <c>procesar</c>: resumen y filas.</summary>
public sealed record AsistenciaSesionResponse(ResumenAsistenciaResponse Resumen, IReadOnlyList<AsistenciaResponse> Filas);

/// <summary>Respuesta de la vista previa: resumen, filas y advertencias (p. ej. <c>MARGEN_EVENTOS_PENDIENTE</c>).</summary>
public sealed record VistaPreviaAsistenciaResponse(
    ResumenAsistenciaResponse Resumen,
    IReadOnlyList<AsistenciaResponse> Filas,
    IReadOnlyList<string> Advertencias);

/// <summary>Conteo de filas por estado.</summary>
public sealed record TotalesAsistenciaResponse(int Total, int Presentes, int Tardes, int Ausentes, int Justificados);

/// <summary>Cambio de estado de una fila en un recálculo (solo Id).</summary>
public sealed record CambioEstadoAsistenciaResponse(int EstudianteId, string Anterior, string Nuevo);

/// <summary>
/// Resultado del recálculo. <c>nuevas + actualizadas + sinCambios</c> = filas del universo actual;
/// <c>manualesConservadas</c> cuenta las filas manuales de ese universo (conservan su estado).
/// </summary>
public sealed record RecalculoAsistenciaResponse(
    TotalesAsistenciaResponse Totales,
    int Nuevas,
    int Actualizadas,
    int SinCambios,
    int ManualesConservadas,
    IReadOnlyList<CambioEstadoAsistenciaResponse> CambiosDeEstado);

/// <summary><c>AjusteAsistenciaDto</c>.</summary>
public sealed record AjusteAsistenciaResponse(
    int Id,
    string EstadoAnterior,
    string EstadoNuevo,
    string Motivo,
    UsuarioAuditoriaResponse Usuario,
    DateTime FechaUtc)
{
    /// <summary>Representación segura para logs: sin el motivo.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", EstadoAnterior = ").Append(EstadoAnterior)
            .Append(", EstadoNuevo = ").Append(EstadoNuevo);
        return true;
    }
}

/// <summary>Asignatura dentro de <c>MiAsistenciaDto</c>.</summary>
public sealed record AsignaturaMiAsistenciaResponse(int Id, string Codigo, string Nombre);

/// <summary><c>MiAsistenciaDto</c> (Estudiante). No incluye el motivo de los ajustes.</summary>
public sealed record MiAsistenciaResponse(
    int SesionId,
    AsignaturaMiAsistenciaResponse Asignatura,
    string Titulo,
    DateTime InicioRealUtc,
    string Estado,
    decimal PorcentajeConexion,
    decimal MinutosConectado,
    bool EsAjusteManual,
    ExplicacionResponse Explicacion);

/// <summary>Cuerpo opcional de <c>POST /api/sesiones/{id}/asistencia/procesar</c>.</summary>
public sealed record ProcesarAsistenciaRequest
{
    /// <summary>Confirma el proceso de una sesión corta (solo Administrador). Por defecto, <c>false</c>.</summary>
    public bool? ConfirmarSesionCorta { get; init; }
}

/// <summary>Cuerpo de <c>PATCH /api/sesiones/{id}/asistencia/{estudianteId}</c>.</summary>
public sealed record AjustarAsistenciaRequest
{
    /// <summary>Patrón del estado (distingue mayúsculas).</summary>
    public const string PatronEstado = "^(Presente|Tarde|Ausente|Justificado)$";

    /// <summary>Nuevo estado: <c>Presente</c>, <c>Tarde</c>, <c>Ausente</c> o <c>Justificado</c>.</summary>
    [Required(ErrorMessage = "El estado es obligatorio.")]
    [RegularExpression(PatronEstado, ErrorMessage = "El estado debe ser 'Presente', 'Tarde', 'Ausente' o 'Justificado'.")]
    public string? Estado { get; init; }

    /// <summary>Motivo del ajuste (1 a 500 caracteres, obligatorio). Nunca se registra en los logs.</summary>
    [Required(ErrorMessage = "El motivo es obligatorio.")]
    [StringLength(500, ErrorMessage = "El motivo no puede superar 500 caracteres.")]
    public string? Motivo { get; init; }

    /// <summary>Representación segura para logs: sin el motivo.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Estado = ").Append(Estado);
        return true;
    }
}
