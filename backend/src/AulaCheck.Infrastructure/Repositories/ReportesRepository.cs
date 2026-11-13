using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core de <see cref="IReportesRepository"/> (Fase 9). Solo lectura: consultas sin rastreo y
/// proyectadas (nunca se cargan entidades completas). Las fechas se marcan como UTC.
/// </summary>
internal sealed class ReportesRepository(AulaCheckDbContext db) : IReportesRepository
{
    /// <inheritdoc />
    public Task<AsignaturaReporte?> ObtenerAsignaturaAsync(int asignaturaId, CancellationToken cancellationToken = default)
        => db.Asignaturas.AsNoTracking()
            .Where(a => a.Id == asignaturaId)
            .Select(a => new AsignaturaReporte(a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AsignaturaReporte>> ObtenerAsignaturasAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var lista = ids.ToList();
        return await db.Asignaturas.AsNoTracking()
            .Where(a => lista.Contains(a.Id))
            .OrderBy(a => a.Codigo)
            .ThenBy(a => a.Id)
            .Select(a => new AsignaturaReporte(a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistroReporte>> ListarRegistrosAsync(FiltroRegistrosReporte filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.Asistencias.AsNoTracking()
            .Where(a => a.SesionClase.Estado == EstadoSesion.Procesada
                && a.SesionClase.InicioRealUtc != null
                && a.SesionClase.FinRealUtc != null);
        if (filtro.AsignaturaId is { } asignaturaId)
        {
            consulta = consulta.Where(a => a.SesionClase.AsignaturaId == asignaturaId);
        }

        if (filtro.EstudianteId is { } estudianteId)
        {
            consulta = consulta.Where(a => a.EstudianteId == estudianteId);
        }

        if (filtro.DocenteId is { } docenteId)
        {
            consulta = consulta.Where(a => a.SesionClase.Asignatura.DocenteId == docenteId);
        }

        if (filtro.DesdeUtc is { } desde)
        {
            consulta = consulta.Where(a => a.SesionClase.InicioRealUtc >= desde);
        }

        if (filtro.HastaUtc is { } hasta)
        {
            consulta = consulta.Where(a => a.SesionClase.InicioRealUtc < hasta);
        }

        var filas = await consulta
            .OrderBy(a => a.SesionClase.InicioRealUtc)
            .ThenBy(a => a.SesionClaseId)
            .ThenBy(a => a.EstudianteId)
            .Select(a => new
            {
                a.SesionClaseId,
                a.SesionClase.AsignaturaId,
                a.SesionClase.Titulo,
                a.SesionClase.InicioRealUtc,
                a.SesionClase.FinRealUtc,
                a.SesionClase.ToleranciaMinutos,
                a.SesionClase.PorcentajeMinimo,
                a.EstudianteId,
                a.Estado,
                a.PrimeraEntradaUtc,
                a.MinutosConectado,
                a.PorcentajeConexion,
                a.EsAjusteManual,
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new RegistroReporte(
                f.SesionClaseId,
                f.AsignaturaId,
                f.Titulo,
                DateTime.SpecifyKind(f.InicioRealUtc!.Value, DateTimeKind.Utc),
                DateTime.SpecifyKind(f.FinRealUtc!.Value, DateTimeKind.Utc),
                f.ToleranciaMinutos,
                f.PorcentajeMinimo,
                f.EstudianteId,
                f.Estado,
                FechasSql.ComoUtc(f.PrimeraEntradaUtc),
                f.MinutosConectado,
                f.PorcentajeConexion,
                f.EsAjusteManual))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, EstudianteReporte>> ObtenerEstudiantesAsync(
        IReadOnlyCollection<int> ids,
        int asignaturaId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<int, EstudianteReporte>();
        }

        var lista = ids.ToList();
        return await db.Estudiantes.AsNoTracking()
            .Where(e => lista.Contains(e.Id))
            .Select(e => new EstudianteReporte(
                e.Id,
                e.NumeroCuenta,
                e.NombreCompleto,
                db.Matriculas.Any(m => m.EstudianteId == e.Id && m.AsignaturaId == asignaturaId && m.Estado == EstadoMatricula.Activa)))
            .ToDictionaryAsync(e => e.Id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<EstudianteReporte?> ObtenerEstudianteAsync(int estudianteId, CancellationToken cancellationToken = default)
        => db.Estudiantes.AsNoTracking()
            .Where(e => e.Id == estudianteId)
            .Select(e => new EstudianteReporte(e.Id, e.NumeroCuenta, e.NombreCompleto, false))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> ListarAsignaturasConMatriculaActivaAsync(int estudianteId, CancellationToken cancellationToken = default)
        => await db.Matriculas.AsNoTracking()
            .Where(m => m.EstudianteId == estudianteId && m.Estado == EstadoMatricula.Activa)
            .Select(m => m.AsignaturaId)
            .Distinct()
            .ToListAsync(cancellationToken);
}
