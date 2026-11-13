using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Desenlace de guardar los cambios pendientes.</summary>
public enum ResultadoGuardado
{
    /// <summary>Los cambios se guardaron.</summary>
    Guardado = 1,

    /// <summary>
    /// La base rechazó los cambios por un índice o restricción única (SQL Server 2601/2627): otra petición simultánea
    /// pasó la misma comprobación previa de duplicados. No se guardó nada.
    /// </summary>
    Duplicado = 2,

    /// <summary>
    /// La base rechazó los cambios por una clave foránea (SQL Server 547): p. ej. se borró un registro con
    /// dependencias creadas a la vez, o se referenció un registro borrado a la vez. No se guardó nada.
    /// </summary>
    ReferenciaInvalida = 3,

    /// <summary>
    /// La fila que se iba a modificar o borrar ya no existe (otra petición la borró a la vez). No se guardó nada.
    /// </summary>
    RegistroInexistente = 4,

    /// <summary>
    /// Fase 7 (D7-1): la base rechazó un evento de participante por el índice único global de su clave de idempotencia
    /// (<c>UX_EventosParticipante_ClaveIdempotencia</c>). No es un problema de concurrencia: reintentar no lo resuelve.
    /// Solo lo produce la ingesta de eventos; los demás índices únicos siguen informándose como <see cref="Duplicado"/>.
    /// No se guardó nada.
    /// </summary>
    ClaveIdempotenciaDuplicada = 5,

    /// <summary>
    /// Fase 8 (D8-1): la base rechazó los cambios por una restricción CHECK (SQL Server 547 sobre una restricción
    /// <c>CK_</c>). No es una carrera sino un dato que el dominio debió rechazar (o un esquema sin migrar): es un error
    /// interno. Antes se informaba como <see cref="ReferenciaInvalida"/>; los servicios que no lo distinguen lo tratan
    /// igual que antes (rama por defecto). No se guardó nada.
    /// </summary>
    RestriccionDatos = 6,
}

/// <summary>
/// Guarda en una sola transacción (un único <c>SaveChanges</c>) todos los cambios pendientes de los repositorios de la
/// petición. Traduce las violaciones de unicidad y de clave foránea a <see cref="ResultadoGuardado"/>; cualquier
/// otro error se propaga.
/// </summary>
public interface IUnidadDeTrabajo
{
    /// <summary>Guarda los cambios pendientes.</summary>
    Task<ResultadoGuardado> GuardarCambiosAsync(CancellationToken cancellationToken = default);
}

/// <summary>Docente dentro de una asignatura.</summary>
public sealed record DocenteResumen(int Id, string NombreCompleto, string CodigoEmpleado);

/// <summary>
/// Asignatura con su docente, el número de matrículas activas y (Fase 6) sus parámetros de asistencia
/// predeterminados. Estos dos últimos tienen valor por defecto para no romper a quien construye el record con los
/// campos de la Fase 4 (cambio aditivo).
/// </summary>
public sealed record AsignaturaDetalle(
    int Id,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    bool Activa,
    DocenteResumen Docente,
    int EstudiantesMatriculados,
    int ToleranciaMinutosPredeterminada = SesionClase.ToleranciaPorDefecto,
    decimal PorcentajeMinimoPredeterminado = SesionClase.PorcentajeMinimoPorDefecto);

/// <summary>Docente con los datos públicos de su usuario (nunca el hash de la contraseña ni el sello).</summary>
public sealed record DocenteDetalle(
    int Id,
    int UsuarioId,
    string CodigoEmpleado,
    string NombreCompleto,
    string Email,
    string? Departamento);

/// <summary>Ficha académica de un estudiante.</summary>
public sealed record EstudianteDetalle(
    int Id,
    string NumeroCuenta,
    string NombreCompleto,
    string EmailInstitucional,
    bool Activo,
    int? UsuarioId);

/// <summary>Matrícula de un estudiante en una asignatura, con los datos del estudiante.</summary>
public sealed record MatriculaDetalle(
    int AsignaturaId,
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    string EmailInstitucional,
    string Estado,
    DateTime FechaMatriculaUtc);

/// <summary>Filtros del listado de asignaturas.</summary>
/// <param name="NumeroPagina">Página (desde 1).</param>
/// <param name="Tamano">Tamaño de página (1 a 100).</param>
/// <param name="Buscar">Texto en código o nombre (ya recortado; <c>null</c> sin filtro).</param>
/// <param name="Periodo">Periodo exacto (ya recortado; <c>null</c> sin filtro).</param>
/// <param name="Activa">Estado (<c>null</c> sin filtro).</param>
/// <param name="DocenteId">Solo las de este docente (<c>null</c> = todas).</param>
public sealed record FiltroAsignaturas(int NumeroPagina, int Tamano, string? Buscar, string? Periodo, bool? Activa, int? DocenteId);

/// <summary>Filtros del listado de estudiantes.</summary>
/// <param name="NumeroPagina">Página (desde 1).</param>
/// <param name="Tamano">Tamaño de página (1 a 100).</param>
/// <param name="Buscar">Texto en número de cuenta, nombre o correo (ya recortado; <c>null</c> sin filtro).</param>
/// <param name="Activo">Estado (<c>null</c> sin filtro).</param>
public sealed record FiltroEstudiantes(int NumeroPagina, int Tamano, string? Buscar, bool? Activo);

/// <summary>Datos mínimos de una asignatura para autorizar y validar operaciones (sin rastreo).</summary>
public sealed record EstadoAsignatura(int Id, int DocenteId, bool Activa);

/// <summary>Registros que impiden borrar físicamente una asignatura.</summary>
public sealed record DependenciasAsignatura(bool Matriculas, bool Sesiones, bool VinculosExternos)
{
    /// <summary>Indica si hay alguna dependencia.</summary>
    public bool Alguna => Matriculas || Sesiones || VinculosExternos;
}

/// <summary>Registros que impiden borrar físicamente la ficha de un estudiante.</summary>
public sealed record DependenciasEstudiante(
    bool Matriculas,
    bool Participaciones,
    bool Asistencias,
    bool EventosParticipante,
    bool VinculosExternos,
    bool UsuarioVinculado)
{
    /// <summary>Indica si hay alguna dependencia.</summary>
    public bool Alguna => Matriculas || Participaciones || Asistencias || EventosParticipante || VinculosExternos || UsuarioVinculado;
}

/// <summary>Asignaturas: lecturas paginadas sin rastreo y entidades rastreadas para modificarlas.</summary>
public interface IAsignaturasRepository
{
    /// <summary>Listado paginado, ordenado por código, sección, periodo e Id.</summary>
    Task<Pagina<AsignaturaDetalle>> ListarAsync(FiltroAsignaturas filtro, CancellationToken cancellationToken = default);

    /// <summary>Detalle de la asignatura, o <c>null</c> si no existe.</summary>
    Task<AsignaturaDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Docente y estado de la asignatura, o <c>null</c> si no existe.</summary>
    Task<EstadoAsignatura?> ObtenerEstadoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Asignatura rastreada (para modificarla o borrarla), o <c>null</c> si no existe.</summary>
    Task<Asignatura?> ObtenerAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Indica si ya existe otra asignatura con el mismo código, sección y periodo.</summary>
    Task<bool> ExisteDuplicadoAsync(string codigo, string seccion, string periodo, int? excluirId, CancellationToken cancellationToken = default);

    /// <summary>Indica si existe el docente.</summary>
    Task<bool> ExisteDocenteAsync(int docenteId, CancellationToken cancellationToken = default);

    /// <summary>Dependencias que impiden el borrado físico.</summary>
    Task<DependenciasAsignatura> ObtenerDependenciasAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Agrega una asignatura nueva (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Agregar(Asignatura asignatura);

    /// <summary>Marca la asignatura para borrarla (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Eliminar(Asignatura asignatura);
}

/// <summary>Fichas de estudiantes: lecturas paginadas sin rastreo y entidades rastreadas para modificarlas.</summary>
public interface IEstudiantesRepository
{
    /// <summary>Listado paginado, ordenado por número de cuenta e Id.</summary>
    Task<Pagina<EstudianteDetalle>> ListarAsync(FiltroEstudiantes filtro, CancellationToken cancellationToken = default);

    /// <summary>Detalle del estudiante, o <c>null</c> si no existe.</summary>
    Task<EstudianteDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Estado del estudiante (<c>true</c> si está activo), o <c>null</c> si no existe.</summary>
    Task<bool?> ObtenerActivoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Estudiante rastreado, con su usuario vinculado cargado si lo tiene; <c>null</c> si no existe.</summary>
    Task<Estudiante?> ObtenerConUsuarioAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Indica si otro estudiante tiene el número de cuenta.</summary>
    Task<bool> ExisteNumeroCuentaAsync(string numeroCuenta, int? excluirId, CancellationToken cancellationToken = default);

    /// <summary>Indica si otro estudiante tiene el correo institucional (ya normalizado).</summary>
    Task<bool> ExisteEmailAsync(string emailInstitucional, int? excluirId, CancellationToken cancellationToken = default);

    /// <summary>Dependencias que impiden el borrado físico.</summary>
    Task<DependenciasEstudiante> ObtenerDependenciasAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Agrega un estudiante nuevo (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Agregar(Estudiante estudiante);

    /// <summary>Marca el estudiante para borrarlo (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Eliminar(Estudiante estudiante);
}

/// <summary>Matrículas de una asignatura.</summary>
public interface IMatriculasRepository
{
    /// <summary>Matrículas de la asignatura (opcionalmente por estado), ordenadas por número de cuenta.</summary>
    Task<IReadOnlyList<MatriculaDetalle>> ListarPorAsignaturaAsync(int asignaturaId, EstadoMatricula? estado, CancellationToken cancellationToken = default);

    /// <summary>Detalle de una matrícula, o <c>null</c> si no existe.</summary>
    Task<MatriculaDetalle?> ObtenerDetalleAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>Matrícula rastreada, o <c>null</c> si no existe.</summary>
    Task<Matricula?> ObtenerAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default);

    /// <summary>Agrega una matrícula nueva (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Agregar(Matricula matricula);
}

/// <summary>Consultas de docentes (solo lectura).</summary>
public interface IConsultasDocentes
{
    /// <summary>Todos los docentes con los datos públicos de su usuario, ordenados por nombre e Id.</summary>
    Task<IReadOnlyList<DocenteDetalle>> ListarAsync(CancellationToken cancellationToken = default);
}
