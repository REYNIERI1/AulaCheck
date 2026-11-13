using System.Text;

namespace AulaCheck.Api.Contracts;

/// <summary>Asignatura de un reporte.</summary>
public sealed record AsignaturaReporteResponse(int Id, string Codigo, string Nombre, string Seccion, string Periodo);

/// <summary>Asignatura abreviada (resumen del estudiante).</summary>
public sealed record AsignaturaBreveResponse(int Id, string Codigo, string Nombre);

/// <summary>Indicadores de una sesión dentro del reporte de una asignatura.</summary>
public sealed record SesionReporteResponse(
    int SesionId,
    string Titulo,
    DateTime InicioRealUtc,
    int Total,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia);

/// <summary><c>IndicadoresEstudianteDto</c>. Cifras con 2 decimales fijos.</summary>
public sealed record IndicadoresEstudianteResponse(
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    bool MatriculaActiva,
    int Sesiones,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    decimal PorcentajeAsistenciaConJustificados,
    decimal PromedioConexion,
    decimal MinutosConectados,
    bool EnRiesgo)
{
    /// <summary>Representación segura para logs: número de cuenta y nombre enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(EstudianteId)
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto));
        return true;
    }
}

/// <summary>Totales del reporte de una asignatura.</summary>
public sealed record TotalesReporteResponse(
    int Sesiones,
    int Registros,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    int EstudiantesEnRiesgo);

/// <summary><c>ReporteAsignaturaDto</c>.</summary>
public sealed record ReporteAsignaturaResponse(
    AsignaturaReporteResponse Asignatura,
    DateTime? Desde,
    DateTime? Hasta,
    decimal UmbralRiesgo,
    IReadOnlyList<SesionReporteResponse> Sesiones,
    IReadOnlyList<IndicadoresEstudianteResponse> Estudiantes,
    TotalesReporteResponse Totales);

/// <summary>Indicadores sin identificar al estudiante (historial por asignatura y resumen propio).</summary>
public sealed record IndicadoresResponse(
    int Sesiones,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    decimal PorcentajeAsistenciaConJustificados,
    decimal PromedioConexion,
    decimal MinutosConectados,
    bool EnRiesgo,
    bool MatriculaActiva);

/// <summary>Estudiante del historial.</summary>
public sealed record EstudianteHistorialResponse(int Id, string NumeroCuenta, string NombreCompleto)
{
    /// <summary>Representación segura para logs: número de cuenta y nombre enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto));
        return true;
    }
}

/// <summary>Indicadores del estudiante en una asignatura del historial.</summary>
public sealed record HistorialAsignaturaResponse(AsignaturaReporteResponse Asignatura, IndicadoresResponse Indicadores);

/// <summary>Registro del historial (una sesión procesada). No incluye el motivo de los ajustes.</summary>
public sealed record RegistroHistorialResponse(
    int SesionId,
    int AsignaturaId,
    string Titulo,
    DateTime InicioRealUtc,
    string Estado,
    decimal PorcentajeConexion,
    decimal MinutosConectado,
    bool EsAjusteManual,
    ExplicacionResponse Explicacion);

/// <summary><c>HistorialEstudianteDto</c>.</summary>
public sealed record HistorialEstudianteResponse(
    EstudianteHistorialResponse Estudiante,
    IReadOnlyList<HistorialAsignaturaResponse> PorAsignatura,
    IReadOnlyList<RegistroHistorialResponse> Registros);

/// <summary><c>ResumenAsignaturaEstudianteDto</c>.</summary>
public sealed record ResumenAsignaturaEstudianteResponse(
    AsignaturaBreveResponse Asignatura,
    int Sesiones,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    decimal PorcentajeAsistenciaConJustificados,
    bool EnRiesgo);
