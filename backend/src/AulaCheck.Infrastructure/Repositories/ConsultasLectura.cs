using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>Utilidades comunes de las consultas de lectura.</summary>
internal static class FechasSql
{
    /// <summary>SQL Server devuelve <c>datetime2</c> con <c>Kind=Unspecified</c>; se marcan como UTC (se serializan con 'Z').</summary>
    public static DateTime? ComoUtc(DateTime? fecha)
        => fecha is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null;
}

/// <summary>Perfiles académicos por <c>UsuarioId</c> (sin navegaciones desde Usuario). Solo lectura.</summary>
internal sealed class PerfilesAcademicos(AulaCheckDbContext db) : IPerfilesAcademicos
{
    /// <inheritdoc />
    public Task<PerfilDocente?> ObtenerDocentePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => db.Docentes.AsNoTracking()
            .Where(d => d.UsuarioId == usuarioId)
            .Select(d => new PerfilDocente(d.Id, d.CodigoEmpleado, d.Departamento))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<PerfilEstudiante?> ObtenerEstudiantePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking()
            .Where(e => e.UsuarioId == usuarioId)
            .Select(e => new PerfilEstudiante(e.Id, e.NumeroCuenta, e.EmailInstitucional))
            .FirstOrDefaultAsync(cancellationToken);
}

/// <summary>Listado de usuarios sin el hash de la contraseña. Solo lectura.</summary>
internal sealed class ConsultasUsuarios(AulaCheckDbContext db) : IConsultasUsuarios
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UsuarioResumen>> ListarAsync(CancellationToken cancellationToken = default)
    {
        // Proyección explícita: PasswordHash nunca sale de la base.
        var filas = await db.Usuarios.AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new { u.Id, u.Email, u.NombreCompleto, u.Rol, u.Activo, u.UltimoAccesoUtc })
            .ToListAsync(cancellationToken);

        return filas
            .Select(u => new UsuarioResumen(u.Id, u.Email, u.NombreCompleto, u.Rol.ToString(), u.Activo, FechasSql.ComoUtc(u.UltimoAccesoUtc)))
            .ToList();
    }
}

/// <summary>Consultas académicas del usuario autenticado. Solo lectura.</summary>
internal sealed class ConsultasAcademicas(AulaCheckDbContext db) : IConsultasAcademicas
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<AsignaturaDocente>> ListarAsignaturasDelDocenteAsync(int usuarioId, CancellationToken cancellationToken = default)
        => await (
            from a in db.Asignaturas.AsNoTracking()
            join d in db.Docentes.AsNoTracking() on a.DocenteId equals d.Id
            where d.UsuarioId == usuarioId
            orderby a.Periodo, a.Codigo, a.Seccion
            select new AsignaturaDocente(
                a.Id,
                a.Codigo,
                a.Nombre,
                a.Seccion,
                a.Periodo,
                a.Matriculas.Count(m => m.Estado == EstadoMatricula.Activa)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MatriculaEstudiante>> ListarMatriculasDelEstudianteAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        var filas = await (
            from m in db.Matriculas.AsNoTracking()
            join e in db.Estudiantes.AsNoTracking() on m.EstudianteId equals e.Id
            join a in db.Asignaturas.AsNoTracking() on m.AsignaturaId equals a.Id
            where e.UsuarioId == usuarioId
            orderby a.Periodo, a.Codigo, a.Seccion
            select new { m.AsignaturaId, a.Codigo, a.Nombre, a.Seccion, a.Periodo, m.Estado })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new MatriculaEstudiante(f.AsignaturaId, f.Codigo, f.Nombre, f.Seccion, f.Periodo, f.Estado.ToString()))
            .ToList();
    }
}
