using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Asistencia;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core de <see cref="IAsistenciasRepository"/> (Fase 8). Comparte el DbContext de la petición con
/// la unidad de trabajo y la ejecución serializada. Las lecturas sin rastreo marcan las fechas como UTC.
/// </summary>
internal sealed class AsistenciasRepository(AulaCheckDbContext db) : IAsistenciasRepository
{
    /// <inheritdoc />
    public async Task<SesionParaAsistencia?> ObtenerSesionAsync(int sesionId, CancellationToken cancellationToken = default)
    {
        var f = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Id == sesionId)
            .Select(s => new
            {
                s.Id,
                s.AsignaturaId,
                s.Asignatura.DocenteId,
                s.Estado,
                s.InicioRealUtc,
                s.FinRealUtc,
                s.ToleranciaMinutos,
                s.PorcentajeMinimo,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return f is null
            ? null
            : new SesionParaAsistencia(
                f.Id,
                f.AsignaturaId,
                f.DocenteId,
                f.Estado,
                FechasSql.ComoUtc(f.InicioRealUtc),
                FechasSql.ComoUtc(f.FinRealUtc),
                f.ToleranciaMinutos,
                f.PorcentajeMinimo);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> ListarEstudiantesConMatriculaActivaAsync(int asignaturaId, CancellationToken cancellationToken = default)
        => await db.Matriculas.AsNoTracking()
            .Where(m => m.AsignaturaId == asignaturaId && m.Estado == EstadoMatricula.Activa)
            .Select(m => m.EstudianteId)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<IntervaloConexion>> ListarIntervalosAsync(int sesionId, CancellationToken cancellationToken = default)
    {
        var filas = await db.Participaciones.AsNoTracking()
            .Where(p => p.SesionClaseId == sesionId)
            .OrderBy(p => p.EstudianteId)
            .ThenBy(p => p.EntradaUtc)
            .ThenBy(p => p.Id)
            .Select(p => new { p.EstudianteId, p.EntradaUtc, p.SalidaUtc })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new IntervaloConexion(f.EstudianteId, DateTime.SpecifyKind(f.EntradaUtc, DateTimeKind.Utc), FechasSql.ComoUtc(f.SalidaUtc)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, EstudianteDeAsistencia>> ObtenerEstudiantesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<int, EstudianteDeAsistencia>();
        }

        var lista = ids.ToList();
        return await db.Estudiantes.AsNoTracking()
            .Where(e => lista.Contains(e.Id))
            .Select(e => new EstudianteDeAsistencia(e.Id, e.NumeroCuenta, e.NombreCompleto))
            .ToDictionaryAsync(e => e.Id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<List<Asistencia>> ListarAsistenciasAsync(int sesionId, bool paraActualizar, CancellationToken cancellationToken = default)
    {
        var consulta = paraActualizar ? db.Asistencias : db.Asistencias.AsNoTracking();
        return consulta
            .Where(a => a.SesionClaseId == sesionId)
            .OrderBy(a => a.EstudianteId)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<Asistencia?> ObtenerAsistenciaParaActualizarAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default)
        => db.Asistencias.FirstOrDefaultAsync(a => a.SesionClaseId == sesionId && a.EstudianteId == estudianteId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExisteAsistenciaAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default)
        => db.Asistencias.AsNoTracking().AnyAsync(a => a.SesionClaseId == sesionId && a.EstudianteId == estudianteId, cancellationToken);

    /// <inheritdoc />
    public void AgregarAsistencia(Asistencia asistencia) => db.Asistencias.Add(asistencia);

    /// <inheritdoc />
    public Task<int> MarcarProcesadaAsync(int sesionId, CancellationToken cancellationToken = default)
        => db.SesionesClase
            .Where(s => s.Id == sesionId && s.Estado == EstadoSesion.Finalizada)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Estado, EstadoSesion.Procesada), cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AjusteAsistenciaLectura>> ListarAjustesAsync(int sesionId, int estudianteId, CancellationToken cancellationToken = default)
    {
        var filas = await db.AjustesAsistencia.AsNoTracking()
            .Where(a => a.Asistencia.SesionClaseId == sesionId && a.Asistencia.EstudianteId == estudianteId)
            .OrderBy(a => a.FechaUtc)
            .ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.EstadoAnterior,
                a.EstadoNuevo,
                a.Motivo,
                a.UsuarioId,
                a.Usuario.NombreCompleto,
                a.Usuario.Rol,
                a.FechaUtc,
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new AjusteAsistenciaLectura(
                f.Id,
                f.EstadoAnterior,
                f.EstadoNuevo,
                f.Motivo,
                new UsuarioAuditoria(f.UsuarioId, f.NombreCompleto, f.Rol.ToString()),
                DateTime.SpecifyKind(f.FechaUtc, DateTimeKind.Utc)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<Pagina<MiAsistenciaLectura>> ListarDelEstudianteAsync(FiltroMisAsistencias filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.Asistencias.AsNoTracking()
            .Where(a => a.EstudianteId == filtro.EstudianteId && a.SesionClase.Estado == EstadoSesion.Procesada);
        if (filtro.AsignaturaId is { } asignaturaId)
        {
            consulta = consulta.Where(a => a.SesionClase.AsignaturaId == asignaturaId);
        }

        var pagina = await Listados.PaginarAsync(
            consulta,
            q => q.OrderByDescending(a => a.SesionClase.InicioRealUtc).ThenByDescending(a => a.SesionClaseId),
            a => new FilaMiAsistencia(
                a.SesionClaseId,
                a.SesionClase.AsignaturaId,
                a.SesionClase.Asignatura.Codigo,
                a.SesionClase.Asignatura.Nombre,
                a.SesionClase.Titulo,
                a.SesionClase.InicioRealUtc,
                a.SesionClase.FinRealUtc,
                a.SesionClase.ToleranciaMinutos,
                a.SesionClase.PorcentajeMinimo,
                a.Estado,
                a.PrimeraEntradaUtc,
                a.MinutosConectado,
                a.PorcentajeConexion,
                a.EsAjusteManual),
            filtro.NumeroPagina,
            filtro.Tamano,
            cancellationToken);

        var items = pagina.Items
            .Select(f => new MiAsistenciaLectura(
                f.SesionId,
                f.AsignaturaId,
                f.AsignaturaCodigo,
                f.AsignaturaNombre,
                f.Titulo,
                FechasSql.ComoUtc(f.InicioRealUtc) ?? default,
                FechasSql.ComoUtc(f.FinRealUtc ?? f.InicioRealUtc) ?? default,
                f.ToleranciaMinutos,
                f.PorcentajeMinimo,
                f.Estado,
                FechasSql.ComoUtc(f.PrimeraEntradaUtc),
                f.MinutosConectado,
                f.PorcentajeConexion,
                f.EsAjusteManual))
            .ToList();
        return new Pagina<MiAsistenciaLectura>(items, pagina.Total, pagina.NumeroPagina, pagina.Tamano);
    }

    /// <summary>Fila plana de la consulta de las asistencias propias (traducible a SQL).</summary>
    internal sealed record FilaMiAsistencia(
        int SesionId,
        int AsignaturaId,
        string AsignaturaCodigo,
        string AsignaturaNombre,
        string Titulo,
        DateTime? InicioRealUtc,
        DateTime? FinRealUtc,
        int ToleranciaMinutos,
        decimal PorcentajeMinimo,
        EstadoAsistencia Estado,
        DateTime? PrimeraEntradaUtc,
        decimal MinutosConectado,
        decimal PorcentajeConexion,
        bool EsAjusteManual);
}
