using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Asistencia;

/// <summary><c>AsistenciaDto</c>: fila de asistencia de un estudiante. Fechas con <c>Kind = Utc</c>.</summary>
public sealed record FilaAsistencia(
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    EstadoAsistencia Estado,
    DateTime? PrimeraEntradaUtc,
    DateTime? UltimaSalidaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion,
    int NumeroReconexiones,
    bool EsAjusteManual,
    DateTime CalculadoEnUtc,
    Explicacion Explicacion)
{
    /// <summary>Representación segura para logs: sin número de cuenta ni nombre.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(EstudianteId).Append(", Estado = ").Append(Estado);
        return true;
    }
}

/// <summary>Conteo de las filas por estado.</summary>
public sealed record TotalesAsistencia(int Total, int Presentes, int Tardes, int Ausentes, int Justificados);

/// <summary><c>ResumenAsistenciaDto</c>. Los porcentajes tienen 2 decimales (0 si no hay filas).</summary>
public sealed record ResumenAsistencia(
    int SesionId,
    EstadoSesion EstadoSesion,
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

/// <summary>Resumen y filas de una sesión (respuesta de <c>procesar</c>).</summary>
public sealed record AsistenciaSesion(ResumenAsistencia Resumen, IReadOnlyList<FilaAsistencia> Filas);

/// <summary>Vista previa: lo que haría el proceso (o el recálculo), sin escribir nada.</summary>
public sealed record VistaPreviaAsistencia(ResumenAsistencia Resumen, IReadOnlyList<FilaAsistencia> Filas, IReadOnlyList<string> Advertencias);

/// <summary>Cambio de estado de una fila en un recálculo (solo Id).</summary>
public sealed record CambioEstadoAsistencia(int EstudianteId, EstadoAsistencia Anterior, EstadoAsistencia Nuevo);

/// <summary>
/// Resultado del recálculo. <c>Nuevas + Actualizadas + SinCambios</c> = filas del universo actual;
/// <c>ManualesConservadas</c> cuenta las filas manuales del universo (su estado se conservó; también cuentan como
/// actualizadas o sin cambios según sus métricas). Las filas de estudiantes fuera del universo no se tocan, pero sí
/// cuentan en <c>Totales</c>.
/// </summary>
public sealed record ResultadoRecalculo(
    TotalesAsistencia Totales,
    int Nuevas,
    int Actualizadas,
    int SinCambios,
    int ManualesConservadas,
    IReadOnlyList<CambioEstadoAsistencia> CambiosDeEstado);

/// <summary><c>MiAsistenciaDto</c> (Estudiante). No incluye el motivo de los ajustes.</summary>
public sealed record MiAsistencia(
    int SesionId,
    int AsignaturaId,
    string AsignaturaCodigo,
    string AsignaturaNombre,
    string Titulo,
    DateTime InicioRealUtc,
    EstadoAsistencia Estado,
    decimal PorcentajeConexion,
    decimal MinutosConectado,
    bool EsAjusteManual,
    Explicacion Explicacion);
