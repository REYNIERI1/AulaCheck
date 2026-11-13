using System.Linq.Expressions;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>Utilidades de los listados: búsqueda con LIKE parametrizado y paginación.</summary>
internal static class Listados
{
    /// <summary>Carácter de escape de los patrones LIKE.</summary>
    public const string Escape = "\\";

    /// <summary>
    /// Patrón "contiene" para LIKE: escapa el propio carácter de escape y los comodines de SQL Server (<c>%</c>,
    /// <c>_</c> y <c>[</c>), de modo que el texto se busca literalmente. Siempre se usa como parámetro.
    /// </summary>
    public static string PatronContiene(string texto)
    {
        var escapado = texto
            .Replace(Escape, Escape + Escape, StringComparison.Ordinal)
            .Replace("%", Escape + "%", StringComparison.Ordinal)
            .Replace("_", Escape + "_", StringComparison.Ordinal)
            .Replace("[", Escape + "[", StringComparison.Ordinal);
        return "%" + escapado + "%";
    }

    /// <summary>
    /// Cuenta el total y obtiene una página de la consulta ya ordenada de forma estable. Si la página está más allá
    /// del final (o el desplazamiento no cabe en un entero), devuelve la página sin elementos y el total real.
    /// </summary>
    public static async Task<Pagina<TResultado>> PaginarAsync<TOrigen, TResultado>(
        IQueryable<TOrigen> consulta,
        Func<IQueryable<TOrigen>, IOrderedQueryable<TOrigen>> ordenar,
        Expression<Func<TOrigen, TResultado>> proyeccion,
        int numeroPagina,
        int tamano,
        CancellationToken cancellationToken)
    {
        var total = await consulta.CountAsync(cancellationToken);
        var desplazamiento = (long)(numeroPagina - 1) * tamano;
        if (total == 0 || desplazamiento >= total)
        {
            return new Pagina<TResultado>([], total, numeroPagina, tamano);
        }

        var items = await ordenar(consulta)
            .Skip((int)desplazamiento)
            .Take(tamano)
            .Select(proyeccion)
            .ToListAsync(cancellationToken);
        return new Pagina<TResultado>(items, total, numeroPagina, tamano);
    }
}

/// <summary>
/// Implementación de <see cref="IUnidadDeTrabajo"/>: un único <c>SaveChanges</c> (una transacción) por operación.
/// </summary>
internal sealed class UnidadDeTrabajo(AulaCheckDbContext db) : IUnidadDeTrabajo
{
    /// <summary>Índice único global de <c>integracion.EventosParticipante.ClaveIdempotencia</c>.</summary>
    internal const string IndiceClaveIdempotencia = "UX_EventosParticipante_ClaveIdempotencia";

    /// <inheritdoc />
    public async Task<ResultadoGuardado> GuardarCambiosAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ResultadoGuardado.Guardado;
        }
        catch (DbUpdateConcurrencyException)
        {
            // La fila a modificar o borrar ya no existe (0 filas afectadas).
            db.ChangeTracker.Clear();
            return ResultadoGuardado.RegistroInexistente;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql)
        {
            // Índice o restricción única: una petición simultánea pasó la misma comprobación previa. La clave de
            // idempotencia de los eventos (D7-1) es única en toda la tabla y se distingue por el nombre del índice,
            // que SQL Server incluye en el mensaje (no se expone ni se registra el mensaje).
            db.ChangeTracker.Clear();
            return sql.Message.Contains(IndiceClaveIdempotencia, StringComparison.OrdinalIgnoreCase)
                ? ResultadoGuardado.ClaveIdempotenciaDuplicada
                : ResultadoGuardado.Duplicado;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 } sql)
        {
            // Clave foránea: dependencia o referencia creada o borrada a la vez. CHECK (D8-1): dato no válido o esquema
            // sin migrar; se distingue por el prefijo del nombre de la restricción (no se expone ni se registra el mensaje).
            db.ChangeTracker.Clear();
            return ErroresSql.EsClaveForanea(sql) ? ResultadoGuardado.ReferenciaInvalida : ResultadoGuardado.RestriccionDatos;
        }
    }
}

/// <summary>Implementación EF Core de <see cref="IAsignaturasRepository"/>.</summary>
internal sealed class AsignaturasRepository(AulaCheckDbContext db) : IAsignaturasRepository
{
    /// <summary>Proyección del detalle: docente (nombre desde su usuario) y número de matrículas activas.</summary>
    private static readonly Expression<Func<Asignatura, AsignaturaDetalle>> Detalle = a => new AsignaturaDetalle(
        a.Id,
        a.Codigo,
        a.Nombre,
        a.Seccion,
        a.Periodo,
        a.Activa,
        new DocenteResumen(a.Docente.Id, a.Docente.Usuario.NombreCompleto, a.Docente.CodigoEmpleado),
        a.Matriculas.Count(m => m.Estado == EstadoMatricula.Activa),
        a.ToleranciaMinutosPredeterminada,
        a.PorcentajeMinimoPredeterminado);

    /// <inheritdoc />
    public Task<Pagina<AsignaturaDetalle>> ListarAsync(FiltroAsignaturas filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.Asignaturas.AsNoTracking();
        if (filtro.DocenteId is { } docenteId)
        {
            consulta = consulta.Where(a => a.DocenteId == docenteId);
        }

        if (filtro.Periodo is { } periodo)
        {
            consulta = consulta.Where(a => a.Periodo == periodo);
        }

        if (filtro.Activa is { } activa)
        {
            consulta = consulta.Where(a => a.Activa == activa);
        }

        if (filtro.Buscar is { } buscar)
        {
            var patron = Listados.PatronContiene(buscar);
            consulta = consulta.Where(a =>
                EF.Functions.Like(a.Codigo, patron, Listados.Escape)
                || EF.Functions.Like(a.Nombre, patron, Listados.Escape));
        }

        return Listados.PaginarAsync(
            consulta,
            q => q.OrderBy(a => a.Codigo).ThenBy(a => a.Seccion).ThenBy(a => a.Periodo).ThenBy(a => a.Id),
            Detalle,
            filtro.NumeroPagina,
            filtro.Tamano,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<AsignaturaDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default)
        => db.Asignaturas.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(Detalle)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<EstadoAsignatura?> ObtenerEstadoAsync(int id, CancellationToken cancellationToken = default)
        => db.Asignaturas.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new EstadoAsignatura(a.Id, a.DocenteId, a.Activa))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<Asignatura?> ObtenerAsync(int id, CancellationToken cancellationToken = default)
        => db.Asignaturas.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExisteDuplicadoAsync(string codigo, string seccion, string periodo, int? excluirId, CancellationToken cancellationToken = default)
        => db.Asignaturas.AsNoTracking().AnyAsync(
            a => a.Codigo == codigo && a.Seccion == seccion && a.Periodo == periodo && (excluirId == null || a.Id != excluirId),
            cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExisteDocenteAsync(int docenteId, CancellationToken cancellationToken = default)
        => db.Docentes.AsNoTracking().AnyAsync(d => d.Id == docenteId, cancellationToken);

    /// <inheritdoc />
    public async Task<DependenciasAsignatura> ObtenerDependenciasAsync(int id, CancellationToken cancellationToken = default)
    {
        // Una sola consulta con tres EXISTS.
        var fila = await db.Asignaturas.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new
            {
                Matriculas = a.Matriculas.Any(),
                Sesiones = a.Sesiones.Any(),
                Vinculos = db.VinculosExternos.Any(v => v.TipoEntidad == TipoEntidadExterna.Asignatura && v.EntidadId == a.Id),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return fila is null
            ? new DependenciasAsignatura(false, false, false)
            : new DependenciasAsignatura(fila.Matriculas, fila.Sesiones, fila.Vinculos);
    }

    /// <inheritdoc />
    public void Agregar(Asignatura asignatura) => db.Asignaturas.Add(asignatura);

    /// <inheritdoc />
    public void Eliminar(Asignatura asignatura) => db.Asignaturas.Remove(asignatura);
}

/// <summary>Implementación EF Core de <see cref="IEstudiantesRepository"/>.</summary>
internal sealed class EstudiantesRepository(AulaCheckDbContext db) : IEstudiantesRepository
{
    private static readonly Expression<Func<Estudiante, EstudianteDetalle>> Detalle = e => new EstudianteDetalle(
        e.Id,
        e.NumeroCuenta,
        e.NombreCompleto,
        e.EmailInstitucional,
        e.Activo,
        e.UsuarioId);

    /// <inheritdoc />
    public Task<Pagina<EstudianteDetalle>> ListarAsync(FiltroEstudiantes filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.Estudiantes.AsNoTracking();
        if (filtro.Activo is { } activo)
        {
            consulta = consulta.Where(e => e.Activo == activo);
        }

        if (filtro.Buscar is { } buscar)
        {
            var patron = Listados.PatronContiene(buscar);
            consulta = consulta.Where(e =>
                EF.Functions.Like(e.NumeroCuenta, patron, Listados.Escape)
                || EF.Functions.Like(e.NombreCompleto, patron, Listados.Escape)
                || EF.Functions.Like(e.EmailInstitucional, patron, Listados.Escape));
        }

        return Listados.PaginarAsync(
            consulta,
            q => q.OrderBy(e => e.NumeroCuenta).ThenBy(e => e.Id),
            Detalle,
            filtro.NumeroPagina,
            filtro.Tamano,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<EstudianteDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(Detalle)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool?> ObtenerActivoAsync(int id, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => (bool?)e.Activo)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// Carga el usuario vinculado (rastreado) para cambiar su estado en el mismo guardado. Sus datos sensibles
    /// (hash de la contraseña, sello) nunca se proyectan hacia la API.
    /// </remarks>
    public Task<Estudiante?> ObtenerConUsuarioAsync(int id, CancellationToken cancellationToken = default)
        => db.Estudiantes
            .Include(e => e.Usuario)
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExisteNumeroCuentaAsync(string numeroCuenta, int? excluirId, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking().AnyAsync(
            e => e.NumeroCuenta == numeroCuenta && (excluirId == null || e.Id != excluirId),
            cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExisteEmailAsync(string emailInstitucional, int? excluirId, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking().AnyAsync(
            e => e.EmailInstitucional == emailInstitucional && (excluirId == null || e.Id != excluirId),
            cancellationToken);

    /// <inheritdoc />
    public async Task<DependenciasEstudiante> ObtenerDependenciasAsync(int id, CancellationToken cancellationToken = default)
    {
        // Una sola consulta con varios EXISTS.
        var fila = await db.Estudiantes.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                Matriculas = e.Matriculas.Any(),
                Participaciones = e.Participaciones.Any(),
                Asistencias = e.Asistencias.Any(),
                Eventos = db.EventosParticipante.Any(ev => ev.EstudianteId == e.Id),
                Vinculos = db.VinculosExternos.Any(v => v.TipoEntidad == TipoEntidadExterna.Estudiante && v.EntidadId == e.Id),
                Usuario = e.UsuarioId != null,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return fila is null
            ? new DependenciasEstudiante(false, false, false, false, false, false)
            : new DependenciasEstudiante(fila.Matriculas, fila.Participaciones, fila.Asistencias, fila.Eventos, fila.Vinculos, fila.Usuario);
    }

    /// <inheritdoc />
    public void Agregar(Estudiante estudiante) => db.Estudiantes.Add(estudiante);

    /// <inheritdoc />
    public void Eliminar(Estudiante estudiante) => db.Estudiantes.Remove(estudiante);
}

/// <summary>Implementación EF Core de <see cref="IMatriculasRepository"/>.</summary>
internal sealed class MatriculasRepository(AulaCheckDbContext db) : IMatriculasRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<MatriculaDetalle>> ListarPorAsignaturaAsync(
        int asignaturaId,
        EstadoMatricula? estado,
        CancellationToken cancellationToken = default)
    {
        var consulta = db.Matriculas.AsNoTracking().Where(m => m.AsignaturaId == asignaturaId);
        if (estado is { } filtro)
        {
            consulta = consulta.Where(m => m.Estado == filtro);
        }

        var filas = await consulta
            .OrderBy(m => m.Estudiante.NumeroCuenta)
            .ThenBy(m => m.EstudianteId)
            .Select(m => new
            {
                m.AsignaturaId,
                m.EstudianteId,
                m.Estudiante.NumeroCuenta,
                m.Estudiante.NombreCompleto,
                m.Estudiante.EmailInstitucional,
                m.Estado,
                m.FechaMatriculaUtc,
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new MatriculaDetalle(
                f.AsignaturaId,
                f.EstudianteId,
                f.NumeroCuenta,
                f.NombreCompleto,
                f.EmailInstitucional,
                f.Estado.ToString(),
                DateTime.SpecifyKind(f.FechaMatriculaUtc, DateTimeKind.Utc)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<MatriculaDetalle?> ObtenerDetalleAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default)
    {
        var f = await db.Matriculas.AsNoTracking()
            .Where(m => m.AsignaturaId == asignaturaId && m.EstudianteId == estudianteId)
            .Select(m => new
            {
                m.AsignaturaId,
                m.EstudianteId,
                m.Estudiante.NumeroCuenta,
                m.Estudiante.NombreCompleto,
                m.Estudiante.EmailInstitucional,
                m.Estado,
                m.FechaMatriculaUtc,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return f is null
            ? null
            : new MatriculaDetalle(
                f.AsignaturaId,
                f.EstudianteId,
                f.NumeroCuenta,
                f.NombreCompleto,
                f.EmailInstitucional,
                f.Estado.ToString(),
                DateTime.SpecifyKind(f.FechaMatriculaUtc, DateTimeKind.Utc));
    }

    /// <inheritdoc />
    public Task<Matricula?> ObtenerAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default)
        => db.Matriculas.SingleOrDefaultAsync(m => m.AsignaturaId == asignaturaId && m.EstudianteId == estudianteId, cancellationToken);

    /// <inheritdoc />
    public void Agregar(Matricula matricula) => db.Matriculas.Add(matricula);
}

/// <summary>Listado de docentes con los datos públicos de su usuario. Solo lectura.</summary>
internal sealed class ConsultasDocentes(AulaCheckDbContext db) : IConsultasDocentes
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocenteDetalle>> ListarAsync(CancellationToken cancellationToken = default)
        => await (
            from d in db.Docentes.AsNoTracking()
            join u in db.Usuarios.AsNoTracking() on d.UsuarioId equals u.Id
            orderby u.NombreCompleto, d.Id

            // Proyección explícita: el hash de la contraseña y el sello de seguridad nunca salen de la base.
            select new DocenteDetalle(d.Id, d.UsuarioId, d.CodigoEmpleado, u.NombreCompleto, u.Email, d.Departamento))
            .ToListAsync(cancellationToken);
}
