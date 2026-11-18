using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core de <see cref="IIngestaZoomRepository"/> (Fase 7). Comparte el DbContext de la petición con
/// la unidad de trabajo y la ejecución serializada. Las lecturas sin rastreo marcan las fechas como UTC.
/// </summary>
internal sealed class IngestaZoomRepository(AulaCheckDbContext db) : IIngestaZoomRepository
{
    /// <inheritdoc />
    public async Task<SesionParaZoom?> ObtenerSesionAsync(int sesionId, CancellationToken cancellationToken = default)
    {
        var f = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Id == sesionId)
            .Select(s => new { s.Id, s.AsignaturaId, s.Asignatura.DocenteId, s.Estado, s.InicioRealUtc, s.FinRealUtc })
            .FirstOrDefaultAsync(cancellationToken);

        return f is null
            ? null
            : new SesionParaZoom(f.Id, f.AsignaturaId, f.DocenteId, f.Estado, FechasSql.ComoUtc(f.InicioRealUtc), FechasSql.ComoUtc(f.FinRealUtc));
    }

    /// <inheritdoc />
    public Task<ReunionResumen?> ObtenerReunionDeSesionAsync(int sesionId, CancellationToken cancellationToken = default)
        => ProyectarReunion(db.ReunionesVirtuales.AsNoTracking().Where(r => r.SesionClaseId == sesionId), cancellationToken);

    /// <inheritdoc />
    public Task<ReunionResumen?> ObtenerReunionPorIdExternoAsync(string proveedor, string idReunionExterna, CancellationToken cancellationToken = default)
        => ProyectarReunion(
            db.ReunionesVirtuales.AsNoTracking().Where(r => r.Proveedor == proveedor && r.IdReunionExterna == idReunionExterna),
            cancellationToken);

    /// <inheritdoc />
    public void AgregarReunion(ReunionVirtual reunion) => db.ReunionesVirtuales.Add(reunion);

    /// <inheritdoc />
    public async Task<IReadOnlyList<EstudianteMatriculado>> ListarMatriculadosActivosAsync(int asignaturaId, CancellationToken cancellationToken = default)
        => await db.Matriculas.AsNoTracking()
            .Where(m => m.AsignaturaId == asignaturaId && m.Estado == EstadoMatricula.Activa && m.Estudiante.Activo)
            .OrderBy(m => m.Estudiante.NumeroCuenta)
            .ThenBy(m => m.EstudianteId)
            .Select(m => new EstudianteMatriculado(
                m.EstudianteId,
                m.Estudiante.NumeroCuenta,
                m.Estudiante.NombreCompleto,
                m.Estudiante.EmailInstitucional))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<List<EventoParticipante>> ListarEventosParaActualizarAsync(int reunionId, CancellationToken cancellationToken = default)
        => db.EventosParticipante
            .Where(e => e.ReunionVirtualId == reunionId)
            .OrderBy(e => e.OcurridoEnUtc)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public void AgregarEvento(EventoParticipante evento) => db.EventosParticipante.Add(evento);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, int>> ObtenerVinculosAsync(int reunionId, CancellationToken cancellationToken = default)
    {
        var filas = await db.VinculosParticipante.AsNoTracking()
            .Where(v => v.ReunionVirtualId == reunionId)
            .Select(v => new { v.IdParticipanteExterno, v.EstudianteId })
            .ToListAsync(cancellationToken);
        return filas.ToDictionary(v => v.IdParticipanteExterno, v => v.EstudianteId, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public void AgregarVinculo(VinculoParticipante vinculo) => db.VinculosParticipante.Add(vinculo);

    /// <inheritdoc />
    public Task<List<Participacion>> ListarParticipacionesParaActualizarAsync(int sesionId, CancellationToken cancellationToken = default)
        => db.Participaciones
            .Where(p => p.SesionClaseId == sesionId)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public void AgregarParticipacion(Participacion participacion) => db.Participaciones.Add(participacion);

    /// <inheritdoc />
    public void EliminarParticipacion(Participacion participacion) => db.Participaciones.Remove(participacion);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipacionLectura>> ListarParticipacionesAsync(int sesionId, CancellationToken cancellationToken = default)
    {
        var filas = await db.Participaciones.AsNoTracking()
            .Where(p => p.SesionClaseId == sesionId)
            .OrderBy(p => p.EstudianteId)
            .ThenBy(p => p.EntradaUtc)
            .ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.EstudianteId, p.Estudiante.NumeroCuenta, p.Estudiante.NombreCompleto, p.EntradaUtc, p.SalidaUtc })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new ParticipacionLectura(
                f.Id,
                f.EstudianteId,
                f.NumeroCuenta,
                f.NombreCompleto,
                DateTime.SpecifyKind(f.EntradaUtc, DateTimeKind.Utc),
                FechasSql.ComoUtc(f.SalidaUtc)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EventoLectura>> ListarEventosAsync(int reunionId, CancellationToken cancellationToken = default)
    {
        var filas = await db.EventosParticipante.AsNoTracking()
            .Where(e => e.ReunionVirtualId == reunionId)
            .OrderBy(e => e.OcurridoEnUtc)
            .ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.IdParticipanteExterno,
                e.NombreMostrado,
                e.Email,
                e.TipoEvento,
                e.OcurridoEnUtc,
                e.RecibidoEnUtc,
                e.EstudianteId,
                e.Resultado,
                e.Anomalia,
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new EventoLectura(
                f.Id,
                f.IdParticipanteExterno,
                f.NombreMostrado,
                f.Email,
                f.TipoEvento,
                DateTime.SpecifyKind(f.OcurridoEnUtc, DateTimeKind.Utc),
                DateTime.SpecifyKind(f.RecibidoEnUtc, DateTimeKind.Utc),
                f.EstudianteId,
                f.Resultado,
                f.Anomalia))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IdentidadUsuario?> ObtenerIdentidadUsuarioAsync(int usuarioId, CancellationToken cancellationToken = default)
        => await db.Usuarios.AsNoTracking()
            .Where(u => u.Id == usuarioId)
            .Select(u => new IdentidadUsuario(u.NombreCompleto, u.Email))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SesionEnCursoEstudiante>> ListarSesionesEnCursoDeEstudianteAsync(int estudianteId, string proveedor, CancellationToken cancellationToken = default)
    {
        var filas = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Estado == EstadoSesion.EnCurso
                        && s.Asignatura.Matriculas.Any(m => m.EstudianteId == estudianteId && m.Estado == EstadoMatricula.Activa)
                        && db.ReunionesVirtuales.Any(r => r.SesionClaseId == s.Id && r.Proveedor == proveedor))
            .OrderBy(s => s.InicioRealUtc)
            .Select(s => new { s.Id, s.AsignaturaId, s.Asignatura.Codigo, s.Asignatura.Nombre, s.Titulo, s.InicioRealUtc })
            .ToListAsync(cancellationToken);
        return filas
            .Select(f => new SesionEnCursoEstudiante(f.Id, f.AsignaturaId, f.Codigo, f.Nombre, f.Titulo, FechasSql.ComoUtc(f.InicioRealUtc)))
            .ToList();
    }

    private static async Task<ReunionResumen?> ProyectarReunion(IQueryable<ReunionVirtual> consulta, CancellationToken cancellationToken)
    {
        var f = await consulta
            .Select(r => new
            {
                r.Id,
                r.SesionClaseId,
                r.Proveedor,
                r.IdReunionExterna,
                r.CreadaEnUtc,
                Eventos = r.Eventos.Count,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return f is null
            ? null
            : new ReunionResumen(f.Id, f.SesionClaseId, f.Proveedor, f.IdReunionExterna, DateTime.SpecifyKind(f.CreadaEnUtc, DateTimeKind.Utc), f.Eventos);
    }
}
