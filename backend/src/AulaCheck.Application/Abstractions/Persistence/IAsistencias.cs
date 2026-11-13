using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;
using AsistenciaEntidad = AulaCheck.Domain.Entities.Academico.Asistencia;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>
/// Datos de una sesión para el proceso de asistencia (Fase 8). Las fechas tienen <c>Kind = Utc</c>.
/// </summary>
public sealed record SesionParaAsistencia(
    int Id,
    int AsignaturaId,
    int DocenteId,
    EstadoSesion Estado,
    DateTime? InicioRealUtc,
    DateTime? FinRealUtc,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo);

/// <summary>Datos de un estudiante que muestran las filas de asistencia (datos personales: no registrar en logs).</summary>
public sealed record EstudianteDeAsistencia(int Id, string NumeroCuenta, string NombreCompleto)
{
    /// <summary>Representación segura para logs: solo el Id.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id);
        return true;
    }
}

/// <summary>Ajuste manual con el usuario que lo hizo (lectura). La fecha tiene <c>Kind = Utc</c>. Contiene el motivo: no registrar en logs.</summary>
public sealed record AjusteAsistenciaLectura(
    int Id,
    EstadoAsistencia EstadoAnterior,
    EstadoAsistencia EstadoNuevo,
    string Motivo,
    UsuarioAuditoria Usuario,
    DateTime FechaUtc)
{
    /// <summary>Representación segura para logs: sin motivo ni nombre.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", EstadoAnterior = ").Append(EstadoAnterior)
            .Append(", EstadoNuevo = ").Append(EstadoNuevo);
        return true;
    }
}

/// <summary>Asistencia del propio estudiante en una sesión procesada (lectura). Fechas con <c>Kind = Utc</c>.</summary>
public sealed record MiAsistenciaLectura(
    int SesionId,
    int AsignaturaId,
    string AsignaturaCodigo,
    string AsignaturaNombre,
    string Titulo,
    DateTime InicioRealUtc,
    DateTime FinRealUtc,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    EstadoAsistencia Estado,
    DateTime? PrimeraEntradaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion,
    bool EsAjusteManual);

/// <summary>Filtro de <c>GET /api/estudiantes/me/asistencias</c>.</summary>
public sealed record FiltroMisAsistencias(int EstudianteId, int? AsignaturaId, int NumeroPagina, int Tamano);

/// <summary>
/// Persistencia del proceso de asistencia (Fase 8). Las escrituras se hacen dentro de la transacción de
/// <see cref="IEjecucionSerializada"/> (bloqueo <c>AulaCheck:Zoom:Sesion:{id}</c>) y se guardan con
/// <see cref="IUnidadDeTrabajo"/>, salvo la transición, que es un <c>UPDATE</c> condicional directo.
/// </summary>
public interface IAsistenciasRepository
{
    /// <summary>Datos de la sesión, o <c>null</c> si no existe.</summary>
    Task<SesionParaAsistencia?> ObtenerSesionAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Ids de los estudiantes con matrícula <b>Activa</b> en la asignatura.</summary>
    Task<IReadOnlyList<int>> ListarEstudiantesConMatriculaActivaAsync(int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>Intervalos de conexión (participaciones) de la sesión.</summary>
    Task<IReadOnlyList<IntervaloConexion>> ListarIntervalosAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Número de cuenta y nombre de los estudiantes indicados (los inexistentes se omiten).</summary>
    Task<IReadOnlyDictionary<int, EstudianteDeAsistencia>> ObtenerEstudiantesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asistencias de la sesión. Con <paramref name="paraActualizar"/> se devuelven rastreadas; si no, sin rastreo (sus
    /// cambios en memoria nunca se guardan).
    /// </summary>
    Task<List<AsistenciaEntidad>> ListarAsistenciasAsync(int sesionId, bool paraActualizar, CancellationToken cancellationToken = default);

    /// <summary>Asistencia de un estudiante en la sesión, rastreada, o <c>null</c>.</summary>
    Task<AsistenciaEntidad?> ObtenerAsistenciaParaActualizarAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>Indica si el estudiante tiene asistencia registrada en la sesión.</summary>
    Task<bool> ExisteAsistenciaAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>Agrega una asistencia nueva.</summary>
    void AgregarAsistencia(AsistenciaEntidad asistencia);

    /// <summary><c>UPDATE … SET Estado = Procesada WHERE Id = @id AND Estado = Finalizada</c>.</summary>
    /// <returns>Filas afectadas (0 o 1).</returns>
    Task<int> MarcarProcesadaAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Ajustes manuales de la asistencia de un estudiante en la sesión, en orden cronológico (fecha e Id).</summary>
    Task<IReadOnlyList<AjusteAsistenciaLectura>> ListarAjustesAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asistencias del estudiante en sesiones <c>Procesada</c>, de la más reciente a la más antigua (inicio real e Id
    /// de la sesión).
    /// </summary>
    Task<Pagina<MiAsistenciaLectura>> ListarDelEstudianteAsync(FiltroMisAsistencias filtro, CancellationToken cancellationToken = default);
}
