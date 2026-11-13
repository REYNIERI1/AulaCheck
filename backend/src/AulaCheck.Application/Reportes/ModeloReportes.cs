using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Asistencia;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Reportes;

/// <summary>Consulta de un reporte: rango sobre <c>InicioRealUtc</c> (<c>desde ≤ inicio &lt; hasta</c>), en UTC.</summary>
public sealed record RangoReporte(DateTime? DesdeUtc, DateTime? HastaUtc);

/// <summary>Indicadores de una sesión dentro del reporte de una asignatura.</summary>
public sealed record SesionReporte(int SesionId, string Titulo, DateTime InicioRealUtc, int Total, int Presentes, int Tardes, int Ausentes, int Justificados, decimal PorcentajeAsistencia);

/// <summary><c>IndicadoresEstudianteDto</c>.</summary>
public sealed record IndicadoresEstudiante(int EstudianteId, string NumeroCuenta, string NombreCompleto, bool MatriculaActiva, Indicadores Indicadores)
{
    /// <summary>Representación segura para logs: sin número de cuenta ni nombre.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(EstudianteId);
        return true;
    }
}

/// <summary>Totales del reporte de una asignatura.</summary>
public sealed record TotalesReporte(int Sesiones, int Registros, int Presentes, int Tardes, int Ausentes, int Justificados, decimal PorcentajeAsistencia, int EstudiantesEnRiesgo);

/// <summary><c>ReporteAsignaturaDto</c>.</summary>
public sealed record ReporteAsignatura(
    AsignaturaReporte Asignatura,
    DateTime? Desde,
    DateTime? Hasta,
    decimal UmbralRiesgo,
    IReadOnlyList<SesionReporte> Sesiones,
    IReadOnlyList<IndicadoresEstudiante> Estudiantes,
    TotalesReporte Totales);

/// <summary>Indicadores del estudiante en una asignatura del historial.</summary>
public sealed record HistorialAsignatura(AsignaturaReporte Asignatura, bool MatriculaActiva, Indicadores Indicadores);

/// <summary>Registro del historial: una sesión procesada. No incluye el motivo de los ajustes.</summary>
public sealed record RegistroHistorial(
    int SesionId,
    int AsignaturaId,
    string AsignaturaCodigo,
    string Titulo,
    DateTime InicioRealUtc,
    EstadoAsistencia Estado,
    decimal PorcentajeConexion,
    decimal MinutosConectado,
    bool EsAjusteManual,
    Explicacion Explicacion);

/// <summary><c>HistorialEstudianteDto</c>.</summary>
public sealed record HistorialEstudiante(
    EstudianteReporte Estudiante,
    IReadOnlyList<HistorialAsignatura> PorAsignatura,
    IReadOnlyList<RegistroHistorial> Registros);

/// <summary><c>ResumenAsignaturaEstudianteDto</c>.</summary>
public sealed record ResumenAsignaturaEstudiante(AsignaturaReporte Asignatura, Indicadores Indicadores);

/// <summary>Archivo CSV generado: bytes (con BOM), nombre ASCII sin datos personales y número de filas de datos.</summary>
public sealed record ArchivoCsv(byte[] Contenido, string NombreArchivo, int Filas);
