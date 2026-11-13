using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Asignatura dentro de <see cref="SesionDetalle"/>.</summary>
public sealed record AsignaturaDeSesion(int Id, string Codigo, string Nombre, string Seccion, string Periodo);

/// <summary>Sesión de clase con su asignatura (<c>SesionDto</c>). Todas las fechas tienen <c>Kind = Utc</c>.</summary>
public sealed record SesionDetalle(
    int Id,
    AsignaturaDeSesion Asignatura,
    string Titulo,
    DateTime InicioProgramadoUtc,
    DateTime FinProgramadoUtc,
    DateTime? InicioRealUtc,
    DateTime? FinRealUtc,
    EstadoSesion Estado,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    bool ParametrosPersonalizados,
    Guid? SerieId);

/// <summary>
/// Datos de una asignatura que necesitan las operaciones sobre sesiones: su docente <b>actual</b>, si está activa y
/// sus parámetros de asistencia predeterminados vigentes.
/// </summary>
public sealed record AsignaturaParaSesiones(
    int Id,
    int DocenteId,
    bool Activa,
    int ToleranciaMinutosPredeterminada,
    decimal PorcentajeMinimoPredeterminado);

/// <summary>
/// Datos mínimos de una sesión para autorizar y validar una operación: la asignatura y su docente actual, el estado y
/// los horarios. Las fechas tienen <c>Kind = Utc</c>.
/// </summary>
public sealed record SesionAcceso(
    int Id,
    int AsignaturaId,
    int DocenteId,
    bool AsignaturaActiva,
    EstadoSesion Estado,
    DateTime InicioProgramadoUtc,
    DateTime FinProgramadoUtc,
    DateTime? InicioRealUtc);

/// <summary>Horario de una sesión existente no cancelada (para buscar conflictos). Fechas con <c>Kind = Utc</c>.</summary>
public sealed record HorarioSesion(int Id, int AsignaturaId, DateTime InicioProgramadoUtc, DateTime FinProgramadoUtc);

/// <summary>Valores efectivos de una sesión programada al editarla (ya validados por el dominio).</summary>
public sealed record ValoresSesionProgramada(
    string Titulo,
    DateTime InicioProgramadoUtc,
    DateTime FinProgramadoUtc,
    int ToleranciaMinutos,
    decimal PorcentajeMinimo,
    bool ParametrosPersonalizados);

/// <summary>Filtros del listado de sesiones.</summary>
/// <param name="NumeroPagina">Página (desde 1).</param>
/// <param name="Tamano">Tamaño de página (1 a 100).</param>
/// <param name="AsignaturaId">Solo las de esta asignatura (<c>null</c> sin filtro).</param>
/// <param name="Estado">Solo las de este estado (<c>null</c> sin filtro).</param>
/// <param name="DesdeUtc">Inicio programado mayor o igual (<c>null</c> sin filtro).</param>
/// <param name="HastaUtc">Inicio programado menor estricto (<c>null</c> sin filtro).</param>
/// <param name="SerieId">Solo las de esta serie (<c>null</c> sin filtro).</param>
/// <param name="DocenteId">Alcance: solo las de las asignaturas de este docente (<c>null</c> = sin límite).</param>
/// <param name="EstudianteId">Alcance: solo las de las asignaturas con matrícula Activa de este estudiante (<c>null</c> = sin límite).</param>
public sealed record FiltroSesiones(
    int NumeroPagina,
    int Tamano,
    int? AsignaturaId,
    EstadoSesion? Estado,
    DateTime? DesdeUtc,
    DateTime? HastaUtc,
    Guid? SerieId,
    int? DocenteId,
    int? EstudianteId);

/// <summary>
/// Sesiones de clase (Fase 6). Las lecturas no rastrean entidades. Las escrituras se hacen dentro de la transacción
/// de <see cref="IEjecucionSerializada"/> y se guardan con <see cref="IUnidadDeTrabajo"/>, salvo las transiciones y
/// la edición, que son <c>UPDATE</c> condicionales directos.
/// </summary>
public interface ISesionesClaseRepository
{
    /// <summary>Listado paginado, ordenado por inicio programado e Id.</summary>
    Task<Pagina<SesionDetalle>> ListarAsync(FiltroSesiones filtro, CancellationToken cancellationToken = default);

    /// <summary>Detalle de la sesión, o <c>null</c> si no existe.</summary>
    Task<SesionDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Sesiones de una serie, ordenadas por inicio programado e Id.</summary>
    Task<IReadOnlyList<SesionDetalle>> ListarPorSerieAsync(Guid serieId, CancellationToken cancellationToken = default);

    /// <summary>Datos de la asignatura para operar con sus sesiones, o <c>null</c> si no existe.</summary>
    Task<AsignaturaParaSesiones?> ObtenerAsignaturaAsync(int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>Datos de acceso de la sesión, o <c>null</c> si no existe.</summary>
    Task<SesionAcceso?> ObtenerAccesoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Sesión sin rastreo (sus cambios en memoria nunca se guardan), o <c>null</c> si no existe.</summary>
    Task<SesionClase?> ObtenerSinRastreoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Estado actual de la sesión, o <c>null</c> si no existe.</summary>
    Task<EstadoSesion?> ObtenerEstadoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Indica si el estudiante tiene matrícula Activa en la asignatura.</summary>
    Task<bool> TieneMatriculaActivaAsync(int estudianteId, int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sesiones no canceladas de <b>todas</b> las asignaturas cuyo docente actual es <paramref name="docenteId"/> que
    /// se solapan con <c>[desdeUtc, hastaUtc)</c>, excepto <paramref name="excluirSesionId"/>.
    /// </summary>
    Task<IReadOnlyList<HorarioSesion>> ListarHorariosDelDocenteAsync(
        int docenteId,
        DateTime desdeUtc,
        DateTime hastaUtc,
        int? excluirSesionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Id de otra sesión <c>EnCurso</c> de las asignaturas del docente (distinta de <paramref name="excluirSesionId"/>),
    /// o <c>null</c> si no hay.
    /// </summary>
    Task<int?> ObtenerOtraSesionEnCursoAsync(int docenteId, int excluirSesionId, CancellationToken cancellationToken = default);

    /// <summary>Agrega una sesión nueva (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Agregar(SesionClase sesion);

    /// <summary>Agrega una entrada de auditoría (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void AgregarAuditoria(AuditoriaSesion auditoria);

    /// <summary>
    /// <c>UPDATE … SET Estado = EnCurso, InicioRealUtc = @inicio WHERE Id = @id AND Estado = Programada</c>.
    /// </summary>
    /// <returns>Filas afectadas (0 o 1).</returns>
    Task<int> IniciarAsync(int id, DateTime inicioRealUtc, CancellationToken cancellationToken = default);

    /// <summary><c>UPDATE … SET Estado = Finalizada, FinRealUtc = @fin WHERE Id = @id AND Estado = EnCurso</c>.</summary>
    /// <returns>Filas afectadas (0 o 1).</returns>
    Task<int> FinalizarAsync(int id, DateTime finRealUtc, CancellationToken cancellationToken = default);

    /// <summary><c>UPDATE … SET Estado = Cancelada WHERE Id = @id AND Estado = Programada</c>.</summary>
    /// <returns>Filas afectadas (0 o 1).</returns>
    Task<int> CancelarAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>UPDATE</c> de los datos editables <c>WHERE Id = @id AND Estado = Programada</c>.
    /// </summary>
    /// <exception cref="ConflictoConcurrenteException">Si la base rechaza el cambio por el índice único de horario.</exception>
    /// <returns>Filas afectadas (0 o 1).</returns>
    Task<int> ActualizarProgramadaAsync(int id, ValoresSesionProgramada valores, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fase 7: pide un bloqueo de aplicación adicional (<c>sp_getapplock</c> exclusivo, de dueño <c>Transaction</c>)
    /// dentro de la transacción en curso de <see cref="IEjecucionSerializada"/>. Se usa en la finalización para tomar,
    /// después del bloqueo del docente, el de la ingesta de la sesión (<c>AulaCheck:Zoom:Sesion:{id}</c>).
    /// </summary>
    /// <returns><c>true</c> si se obtuvo antes de agotar la espera.</returns>
    Task<bool> PedirBloqueoAdicionalAsync(string recurso, TimeSpan espera, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fase 7 (regla 9): cierra en <paramref name="finRealUtc"/> las participaciones abiertas de la sesión. Las abiertas
    /// cuya entrada no es anterior al fin quedarían con duración cero y se eliminan (igual que en la reconstrucción).
    /// </summary>
    /// <returns>Filas afectadas (actualizadas + eliminadas).</returns>
    Task<int> CerrarParticipacionesAbiertasAsync(int sesionId, DateTime finRealUtc, CancellationToken cancellationToken = default);
}

/// <summary>Usuario que hizo una operación auditada (sin correo ni datos sensibles).</summary>
public sealed record UsuarioAuditoria(int Id, string NombreCompleto, string Rol);

/// <summary>Entrada de auditoría de una sesión. <c>Detalle</c> es JSON (o <c>null</c>); la fecha tiene <c>Kind = Utc</c>.</summary>
public sealed record AuditoriaSesionDetalle(
    long Id,
    int SesionId,
    AccionAuditoriaSesion Accion,
    UsuarioAuditoria Usuario,
    DateTime FechaUtc,
    string? Detalle);

/// <summary>Filtros del listado global de auditoría.</summary>
/// <param name="NumeroPagina">Página (desde 1).</param>
/// <param name="Tamano">Tamaño de página (1 a 100).</param>
/// <param name="AsignaturaId">Solo las de sesiones de esta asignatura.</param>
/// <param name="SesionId">Solo las de esta sesión.</param>
/// <param name="UsuarioId">Solo las de este usuario.</param>
/// <param name="Accion">Solo las de esta acción.</param>
/// <param name="DesdeUtc">Fecha mayor o igual.</param>
/// <param name="HastaUtc">Fecha menor estricta.</param>
public sealed record FiltroAuditoriaSesiones(
    int NumeroPagina,
    int Tamano,
    int? AsignaturaId,
    int? SesionId,
    int? UsuarioId,
    AccionAuditoriaSesion? Accion,
    DateTime? DesdeUtc,
    DateTime? HastaUtc);

/// <summary>Consultas de la auditoría de sesiones (solo lectura).</summary>
public interface IAuditoriaSesionesRepository
{
    /// <summary>Entradas de una sesión, de la más antigua a la más reciente (fecha e Id).</summary>
    Task<IReadOnlyList<AuditoriaSesionDetalle>> ListarPorSesionAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Listado global paginado, de la más reciente a la más antigua (fecha e Id).</summary>
    Task<Pagina<AuditoriaSesionDetalle>> ListarAsync(FiltroAuditoriaSesiones filtro, CancellationToken cancellationToken = default);
}

/// <summary>
/// Ejecuta un trabajo dentro de una transacción serializada por un bloqueo exclusivo con nombre, <b>con espera</b>
/// (a diferencia de <see cref="IEjecucionExclusiva"/>, que no espera). Si el trabajo lanza una excepción, la
/// transacción se revierte.
/// </summary>
public interface IEjecucionSerializada
{
    /// <summary>
    /// Abre la transacción y pide el bloqueo <paramref name="recurso"/>, esperando como máximo
    /// <paramref name="espera"/>. Si no se obtiene, revierte y devuelve <c>BloqueoObtenido = false</c>. Si se
    /// obtiene, ejecuta el trabajo y confirma o revierte según su resultado. El trabajo puede reintentarse completo
    /// ante fallos transitorios, así que debe poder repetirse.
    /// </summary>
    Task<EjecucionExclusiva<T>> EjecutarAsync<T>(
        string recurso,
        TimeSpan espera,
        Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo,
        CancellationToken cancellationToken = default);
}
