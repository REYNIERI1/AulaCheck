using AulaCheck.Application.Common;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Fila de la bitácora <c>integracion.Sincronizaciones</c> (sin rastreo).</summary>
public sealed record RegistroSincronizacion(
    int Id,
    string Proveedor,
    string Tipo,
    DateTime InicioUtc,
    DateTime? FinUtc,
    ResultadoSincronizacion Resultado,
    string? Detalle);

/// <summary>Bitácora de sincronizaciones. Los cierres solo afectan a ejecuciones que siguen <c>EnCurso</c>.</summary>
public interface IBitacoraSincronizaciones
{
    /// <summary>Registra una ejecución <c>EnCurso</c> y la confirma de inmediato (fuera de cualquier transacción).</summary>
    Task<int> RegistrarInicioAsync(string proveedor, string tipo, DateTime inicioUtc, string detalle, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cierra la ejecución con el resultado indicado si sigue <c>EnCurso</c>. Devuelve <c>false</c> si no existe o ya
    /// estaba cerrada. Dentro de una transacción, el cierre forma parte de ella.
    /// </summary>
    Task<bool> CerrarAsync(int id, ResultadoSincronizacion resultado, DateTime finUtc, string detalle, CancellationToken cancellationToken = default);

    /// <summary>Indica si la ejecución sigue <c>EnCurso</c>.</summary>
    Task<bool> EstaEnCursoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca como <c>Fallida</c> todas las ejecuciones <c>EnCurso</c> del tipo indicado, salvo <paramref name="excluirId"/>.
    /// <paramref name="detalle"/> recibe el detalle anterior y devuelve el nuevo. Devuelve cuántas se marcaron.
    /// </summary>
    Task<int> MarcarInterrumpidasAsync(string tipo, int excluirId, DateTime finUtc, Func<string?, string> detalle, CancellationToken cancellationToken = default);

    /// <summary>Ejecución del tipo indicado, o <c>null</c> si no existe.</summary>
    Task<RegistroSincronizacion?> ObtenerAsync(int id, string tipo, CancellationToken cancellationToken = default);

    /// <summary>Ejecuciones del tipo indicado, de la más reciente a la más antigua.</summary>
    Task<Pagina<RegistroSincronizacion>> ListarAsync(string tipo, int numeroPagina, int tamano, CancellationToken cancellationToken = default);
}

/// <summary>Datos que hay que leer en bloque para planificar una sincronización con Canvas.</summary>
/// <param name="Proveedor">Proveedor de los vínculos.</param>
/// <param name="Periodo">Periodo solicitado.</param>
/// <param name="IdsCursos">Identificadores externos de los cursos.</param>
/// <param name="CodigosCursos">Códigos de los cursos (para buscar por código, sección y periodo).</param>
/// <param name="EmailsDocentes">Correos de los docentes (normalizados).</param>
/// <param name="IdsEstudiantes">Identificadores externos de los estudiantes.</param>
/// <param name="NumerosCuenta">Números de cuenta (recortados).</param>
/// <param name="EmailsEstudiantes">Correos institucionales (normalizados).</param>
/// <param name="IdsInscripciones">Identificadores externos de las inscripciones.</param>
public sealed record ConsultaEstadoLocalCanvas(
    string Proveedor,
    string Periodo,
    IReadOnlyCollection<string> IdsCursos,
    IReadOnlyCollection<string> CodigosCursos,
    IReadOnlyCollection<string> EmailsDocentes,
    IReadOnlyCollection<string> IdsEstudiantes,
    IReadOnlyCollection<string> NumerosCuenta,
    IReadOnlyCollection<string> EmailsEstudiantes,
    IReadOnlyCollection<string> IdsInscripciones);

/// <summary>Vínculo existente con el proveedor.</summary>
public sealed record VinculoLocal(TipoEntidadExterna Tipo, int EntidadId, string IdExterno);

/// <summary>Asignatura local, con el correo del usuario de su docente.</summary>
public sealed record AsignaturaLocal(int Id, string Codigo, string Nombre, string Seccion, string Periodo, bool Activa, string EmailDocente);

/// <summary>Docente local con el correo de su usuario.</summary>
public sealed record DocenteLocal(int Id, string Email);

/// <summary>Estudiante local.</summary>
public sealed record EstudianteLocal(int Id, string NumeroCuenta, string NombreCompleto, string EmailInstitucional, bool Activo)
{
    /// <summary>Representación segura para logs: solo el Id y el estado.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", Activo = ").Append(Activo);
        return true;
    }
}

/// <summary>
/// Matrícula local. <paramref name="IdExternoVinculo"/> no es <c>null</c> si tiene un vínculo <c>Matricula</c> del
/// proveedor, es decir, si la administra la sincronización.
/// </summary>
public sealed record MatriculaLocal(int Id, int AsignaturaId, int EstudianteId, EstadoMatricula Estado, string? IdExternoVinculo)
{
    /// <summary>Indica si la administra la sincronización.</summary>
    public bool Administrada => IdExternoVinculo is not null;
}

/// <summary>Estado local relevante para una instantánea.</summary>
/// <param name="Vinculos">
/// Vínculos del proveedor: de asignaturas y estudiantes, por identificador externo de la instantánea o por entidad
/// cargada; y de matrículas, por identificador externo de las inscripciones.
/// </param>
/// <param name="Asignaturas">Asignaturas vinculadas o con un código de la instantánea en el periodo.</param>
/// <param name="Docentes">Docentes cuyos correos aparecen en la instantánea.</param>
/// <param name="Estudiantes">Estudiantes vinculados o con un número de cuenta o correo de la instantánea.</param>
/// <param name="Matriculas">Matrículas de las asignaturas cargadas.</param>
public sealed record EstadoLocalCanvas(
    IReadOnlyList<VinculoLocal> Vinculos,
    IReadOnlyList<AsignaturaLocal> Asignaturas,
    IReadOnlyList<DocenteLocal> Docentes,
    IReadOnlyList<EstudianteLocal> Estudiantes,
    IReadOnlyList<MatriculaLocal> Matriculas)
{
    /// <summary>Estado vacío.</summary>
    public static EstadoLocalCanvas Vacio { get; } = new([], [], [], [], []);
}

/// <summary>Lee en bloque (sin consultas N+1) el estado local relevante para una instantánea.</summary>
public interface ILectorEstadoLocalCanvas
{
    /// <summary>Lee el estado local.</summary>
    Task<EstadoLocalCanvas> LeerAsync(ConsultaEstadoLocalCanvas consulta, CancellationToken cancellationToken = default);
}

/// <summary>Aplica un plan de sincronización dentro de la transacción en curso.</summary>
public interface IAplicadorSincronizacionCanvas
{
    /// <summary>
    /// Aplica el plan: un único guardado de los cambios académicos y otro de los vínculos nuevos (necesitan los Id).
    /// </summary>
    /// <exception cref="ConflictoConcurrenteException">Si la base rechaza los cambios por unicidad o referencia.</exception>
    Task AplicarAsync(PlanSincronizacion plan, string proveedor, DateTime ahoraUtc, CancellationToken cancellationToken = default);
}

/// <summary>Resultado del trabajo exclusivo: si se confirma la transacción y el valor devuelto.</summary>
public sealed record TrabajoExclusivo<T>(bool Confirmar, T Valor);

/// <summary>Resultado de <see cref="IEjecucionExclusiva.EjecutarAsync"/>.</summary>
/// <param name="BloqueoObtenido"><c>false</c> si otro proceso tenía el bloqueo (no se ejecutó el trabajo).</param>
/// <param name="Valor">Valor del trabajo, si se ejecutó.</param>
public sealed record EjecucionExclusiva<T>(bool BloqueoObtenido, T? Valor);

/// <summary>
/// Ejecuta un trabajo dentro de una transacción con un bloqueo exclusivo con nombre, sin espera. Si el trabajo lanza
/// una excepción, la transacción se revierte.
/// </summary>
public interface IEjecucionExclusiva
{
    /// <summary>
    /// Abre la transacción y pide el bloqueo <paramref name="recurso"/>. Si se niega, revierte y devuelve
    /// <c>BloqueoObtenido = false</c>. Si se obtiene, ejecuta el trabajo y confirma o revierte según su resultado.
    /// El trabajo puede reintentarse completo ante fallos transitorios, así que debe poder repetirse.
    /// </summary>
    Task<EjecucionExclusiva<T>> EjecutarAsync<T>(
        string recurso,
        Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// La base rechazó los cambios de la sincronización por unicidad, clave foránea o fila inexistente (una edición
/// manual simultánea). El mensaje es genérico: nunca incluye los valores duplicados.
/// </summary>
public sealed class ConflictoConcurrenteException : Exception
{
    /// <summary>Crea la excepción con el mensaje genérico.</summary>
    public ConflictoConcurrenteException()
        : base("La base de datos rechazó los cambios por una modificación simultánea.")
    {
    }

    /// <summary>Crea la excepción con un mensaje.</summary>
    public ConflictoConcurrenteException(string message)
        : base(message)
    {
    }

    /// <summary>Crea la excepción con un mensaje y la causa.</summary>
    public ConflictoConcurrenteException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
