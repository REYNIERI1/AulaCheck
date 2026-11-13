using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Asignatura de un reporte, con su docente actual (solo para autorizar).</summary>
public sealed record AsignaturaReporte(int Id, string Codigo, string Nombre, string Seccion, string Periodo, int DocenteId);

/// <summary>Estudiante de un reporte (datos personales: no registrar en logs).</summary>
public sealed record EstudianteReporte(int Id, string NumeroCuenta, string NombreCompleto, bool MatriculaActiva)
{
    /// <summary>Representación segura para logs: solo el Id.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id);
        return true;
    }
}

/// <summary>
/// Fila de asistencia de una sesión <c>Procesada</c>, proyectada con los datos de la sesión que necesitan los
/// indicadores y la explicación. Fechas con <c>Kind = Utc</c>.
/// </summary>
public sealed record RegistroReporte(
    int SesionId,
    int AsignaturaId,
    string Titulo,
    DateTime InicioRealUtc,
    DateTime FinRealUtc,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    int EstudianteId,
    EstadoAsistencia Estado,
    DateTime? PrimeraEntradaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion,
    bool EsAjusteManual);

/// <summary>Filtro de las filas de un reporte. <c>null</c> = sin filtro.</summary>
/// <param name="AsignaturaId">Solo las de esta asignatura.</param>
/// <param name="EstudianteId">Solo las de este estudiante.</param>
/// <param name="DocenteId">Alcance: solo las de asignaturas cuyo docente actual es este.</param>
/// <param name="DesdeUtc"><c>InicioRealUtc ≥ desde</c>.</param>
/// <param name="HastaUtc"><c>InicioRealUtc &lt; hasta</c>.</param>
public sealed record FiltroRegistrosReporte(int? AsignaturaId, int? EstudianteId, int? DocenteId, DateTime? DesdeUtc, DateTime? HastaUtc);

/// <summary>Consultas de solo lectura de los reportes (Fase 9). Sin rastreo; solo sesiones <c>Procesada</c>.</summary>
public interface IReportesRepository
{
    /// <summary>Asignatura, o <c>null</c> si no existe.</summary>
    Task<AsignaturaReporte?> ObtenerAsignaturaAsync(int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>Asignaturas indicadas (las inexistentes se omiten).</summary>
    Task<IReadOnlyList<AsignaturaReporte>> ObtenerAsignaturasAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Filas de asistencia de sesiones <c>Procesada</c> que cumplen el filtro, por inicio real e Id de sesión.</summary>
    Task<IReadOnlyList<RegistroReporte>> ListarRegistrosAsync(FiltroRegistrosReporte filtro, CancellationToken cancellationToken = default);

    /// <summary>
    /// Estudiantes indicados, con <c>MatriculaActiva</c> respecto de <paramref name="asignaturaId"/> (los inexistentes
    /// se omiten).
    /// </summary>
    Task<IReadOnlyDictionary<int, EstudianteReporte>> ObtenerEstudiantesAsync(IReadOnlyCollection<int> ids, int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>Estudiante (con <c>MatriculaActiva = false</c>), o <c>null</c> si no existe.</summary>
    Task<EstudianteReporte?> ObtenerEstudianteAsync(int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>Ids de las asignaturas en las que el estudiante tiene matrícula <b>Activa</b>.</summary>
    Task<IReadOnlyList<int>> ListarAsignaturasConMatriculaActivaAsync(int estudianteId, CancellationToken cancellationToken = default);
}
