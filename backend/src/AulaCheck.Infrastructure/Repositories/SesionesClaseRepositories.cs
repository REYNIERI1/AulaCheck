using System.Data;
using System.Linq.Expressions;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>
/// Bloqueos de aplicación de SQL Server (<c>sp_getapplock</c>) ligados a una transacción manual que se abre dentro de
/// la estrategia de ejecución de EF Core (obligatorio con <c>EnableRetryOnFailure</c>: una transacción iniciada
/// fuera de la estrategia lanza una excepción).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Cada intento de la estrategia abre su propia transacción, pide el bloqueo y ejecuta el trabajo completo.
/// Ante un fallo transitorio (p. ej. interbloqueo 1205 o una conexión caída) la transacción se revierte, el bloqueo
/// se libera y el trabajo se repite desde cero, con el rastreador de cambios vacío.</item>
/// <item>El bloqueo es de dueño <c>Transaction</c>: se libera solo al confirmar o revertir.</item>
/// <item>Si el <c>COMMIT</c> llega a la base pero se pierde su acuse, la estrategia repite el trabajo: las
/// comprobaciones dentro del bloqueo lo detectan (el horario ya está ocupado o la sesión ya cambió de estado) y la
/// respuesta es un 409, nunca un duplicado ni una transición doble.</item>
/// </list>
/// </remarks>
internal static class BloqueoAplicacionSqlServer
{
    /// <summary>Ejecuta el trabajo en una transacción con el bloqueo <paramref name="recurso"/>.</summary>
    public static async Task<EjecucionExclusiva<T>> EjecutarAsync<T>(
        AulaCheckDbContext db,
        string recurso,
        int esperaMilisegundos,
        Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(recurso);
        ArgumentNullException.ThrowIfNull(trabajo);
        ArgumentOutOfRangeException.ThrowIfNegative(esperaMilisegundos);

        var estrategia = db.Database.CreateExecutionStrategy();
        try
        {
            return await estrategia.ExecuteAsync(
                async ct =>
                {
                    // Cada intento empieza sin entidades rastreadas de un intento anterior.
                    db.ChangeTracker.Clear();
                    await using var transaccion = await db.Database.BeginTransactionAsync(ct);
                    if (!await PedirAsync(db, recurso, esperaMilisegundos, ct))
                    {
                        await transaccion.RollbackAsync(ct);
                        return new EjecucionExclusiva<T>(false, default);
                    }

                    var resultado = await trabajo(ct);
                    if (resultado.Confirmar)
                    {
                        await transaccion.CommitAsync(ct);
                    }
                    else
                    {
                        await transaccion.RollbackAsync(ct);
                        db.ChangeTracker.Clear();
                    }

                    return new EjecucionExclusiva<T>(true, resultado.Valor);
                },
                cancellationToken);
        }
        catch
        {
            // La transacción ya se revirtió al desecharse; se descartan las entidades pendientes.
            db.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>
    /// <c>sp_getapplock</c> exclusivo, de dueño <c>Transaction</c>, con todos sus argumentos como parámetros.
    /// Devuelve <c>true</c> si se concedió (0 o 1) y <c>false</c> si no (-1 tiempo agotado, -2 cancelado,
    /// -3 elegido como víctima de un interbloqueo).
    /// </summary>
    /// <exception cref="InvalidOperationException">Si SQL Server devuelve un error de parámetros (-999).</exception>
    public static async Task<bool> PedirAsync(AulaCheckDbContext db, string recurso, int esperaMilisegundos, CancellationToken cancellationToken)
    {
        var pResultado = new SqlParameter("@Resultado", SqlDbType.Int) { Direction = ParameterDirection.Output };
        var parametros = new object[]
        {
            pResultado,
            new SqlParameter("@Recurso", SqlDbType.NVarChar, 255) { Value = recurso },
            new SqlParameter("@Modo", SqlDbType.VarChar, 32) { Value = "Exclusive" },
            new SqlParameter("@Dueno", SqlDbType.VarChar, 32) { Value = "Transaction" },
            new SqlParameter("@Espera", SqlDbType.Int) { Value = esperaMilisegundos },
        };

        await db.Database.ExecuteSqlRawAsync(
            "EXEC @Resultado = sp_getapplock @Resource = @Recurso, @LockMode = @Modo, @LockOwner = @Dueno, @LockTimeout = @Espera;",
            parametros,
            cancellationToken);

        var codigo = pResultado.Value is int valor ? valor : -999;
        if (codigo == -999)
        {
            throw new InvalidOperationException("No se pudo solicitar el bloqueo de aplicación.");
        }

        return codigo >= 0;
    }
}

/// <summary>
/// Implementación de <see cref="IEjecucionSerializada"/> con SQL Server: transacción dentro de la estrategia de
/// ejecución y <c>sp_getapplock</c> exclusivo con espera (ver <see cref="BloqueoAplicacionSqlServer"/>).
/// </summary>
internal sealed class EjecucionSerializadaSqlServer(AulaCheckDbContext db) : IEjecucionSerializada
{
    /// <inheritdoc />
    public Task<EjecucionExclusiva<T>> EjecutarAsync<T>(
        string recurso,
        TimeSpan espera,
        Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(espera, TimeSpan.Zero);
        var milisegundos = (int)Math.Min(espera.TotalMilliseconds, int.MaxValue);
        return BloqueoAplicacionSqlServer.EjecutarAsync(db, recurso, milisegundos, trabajo, cancellationToken);
    }
}

/// <summary>Implementación EF Core de <see cref="ISesionesClaseRepository"/>.</summary>
internal sealed class SesionesClaseRepository(AulaCheckDbContext db) : ISesionesClaseRepository
{
    /// <summary>Proyección plana (traducible a SQL); las fechas se marcan como UTC al materializar.</summary>
    private static readonly Expression<Func<SesionClase, FilaSesion>> Fila = s => new FilaSesion(
        s.Id,
        s.AsignaturaId,
        s.Asignatura.Codigo,
        s.Asignatura.Nombre,
        s.Asignatura.Seccion,
        s.Asignatura.Periodo,
        s.Titulo,
        s.InicioProgramadoUtc,
        s.FinProgramadoUtc,
        s.InicioRealUtc,
        s.FinRealUtc,
        s.Estado,
        s.ToleranciaMinutos,
        s.PorcentajeMinimo,
        s.ParametrosPersonalizados,
        s.SerieId);

    /// <inheritdoc />
    public async Task<Pagina<SesionDetalle>> ListarAsync(FiltroSesiones filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.SesionesClase.AsNoTracking();
        if (filtro.AsignaturaId is { } asignaturaId)
        {
            consulta = consulta.Where(s => s.AsignaturaId == asignaturaId);
        }

        if (filtro.Estado is { } estado)
        {
            consulta = consulta.Where(s => s.Estado == estado);
        }

        if (filtro.DesdeUtc is { } desde)
        {
            consulta = consulta.Where(s => s.InicioProgramadoUtc >= desde);
        }

        if (filtro.HastaUtc is { } hasta)
        {
            consulta = consulta.Where(s => s.InicioProgramadoUtc < hasta);
        }

        if (filtro.SerieId is { } serieId)
        {
            consulta = consulta.Where(s => s.SerieId == serieId);
        }

        if (filtro.DocenteId is { } docenteId)
        {
            consulta = consulta.Where(s => s.Asignatura.DocenteId == docenteId);
        }

        if (filtro.EstudianteId is { } estudianteId)
        {
            consulta = consulta.Where(s => db.Matriculas.Any(m =>
                m.AsignaturaId == s.AsignaturaId && m.EstudianteId == estudianteId && m.Estado == EstadoMatricula.Activa));
        }

        var pagina = await Listados.PaginarAsync(
            consulta,
            q => q.OrderBy(s => s.InicioProgramadoUtc).ThenBy(s => s.Id),
            Fila,
            filtro.NumeroPagina,
            filtro.Tamano,
            cancellationToken);
        return new Pagina<SesionDetalle>(pagina.Items.Select(Mapear).ToList(), pagina.Total, pagina.NumeroPagina, pagina.Tamano);
    }

    /// <inheritdoc />
    public async Task<SesionDetalle?> ObtenerDetalleAsync(int id, CancellationToken cancellationToken = default)
    {
        var fila = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(Fila)
            .FirstOrDefaultAsync(cancellationToken);
        return fila is null ? null : Mapear(fila);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SesionDetalle>> ListarPorSerieAsync(Guid serieId, CancellationToken cancellationToken = default)
    {
        var filas = await db.SesionesClase.AsNoTracking()
            .Where(s => s.SerieId == serieId)
            .OrderBy(s => s.InicioProgramadoUtc)
            .ThenBy(s => s.Id)
            .Select(Fila)
            .ToListAsync(cancellationToken);
        return filas.Select(Mapear).ToList();
    }

    /// <inheritdoc />
    public Task<AsignaturaParaSesiones?> ObtenerAsignaturaAsync(int asignaturaId, CancellationToken cancellationToken = default)
        => db.Asignaturas.AsNoTracking()
            .Where(a => a.Id == asignaturaId)
            .Select(a => new AsignaturaParaSesiones(a.Id, a.DocenteId, a.Activa, a.ToleranciaMinutosPredeterminada, a.PorcentajeMinimoPredeterminado))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<SesionAcceso?> ObtenerAccesoAsync(int id, CancellationToken cancellationToken = default)
    {
        var f = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new
            {
                s.Id,
                s.AsignaturaId,
                s.Asignatura.DocenteId,
                s.Asignatura.Activa,
                s.Estado,
                s.InicioProgramadoUtc,
                s.FinProgramadoUtc,
                s.InicioRealUtc,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return f is null
            ? null
            : new SesionAcceso(
                f.Id,
                f.AsignaturaId,
                f.DocenteId,
                f.Activa,
                f.Estado,
                Utc(f.InicioProgramadoUtc),
                Utc(f.FinProgramadoUtc),
                FechasSql.ComoUtc(f.InicioRealUtc));
    }

    /// <inheritdoc />
    public Task<SesionClase?> ObtenerSinRastreoAsync(int id, CancellationToken cancellationToken = default)
        => db.SesionesClase.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<EstadoSesion?> ObtenerEstadoAsync(int id, CancellationToken cancellationToken = default)
        => db.SesionesClase.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => (EstadoSesion?)s.Estado)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> TieneMatriculaActivaAsync(int estudianteId, int asignaturaId, CancellationToken cancellationToken = default)
        => db.Matriculas.AsNoTracking().AnyAsync(
            m => m.EstudianteId == estudianteId && m.AsignaturaId == asignaturaId && m.Estado == EstadoMatricula.Activa,
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<HorarioSesion>> ListarHorariosDelDocenteAsync(
        int docenteId,
        DateTime desdeUtc,
        DateTime hastaUtc,
        int? excluirSesionId,
        CancellationToken cancellationToken = default)
    {
        // Intervalos semiabiertos [inicio, fin): se solapan si inicioA < finB y inicioB < finA.
        var filas = await db.SesionesClase.AsNoTracking()
            .Where(s => s.Estado != EstadoSesion.Cancelada
                && s.Asignatura.DocenteId == docenteId
                && s.InicioProgramadoUtc < hastaUtc
                && s.FinProgramadoUtc > desdeUtc
                && (excluirSesionId == null || s.Id != excluirSesionId))
            .OrderBy(s => s.InicioProgramadoUtc)
            .ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.AsignaturaId, s.InicioProgramadoUtc, s.FinProgramadoUtc })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new HorarioSesion(f.Id, f.AsignaturaId, Utc(f.InicioProgramadoUtc), Utc(f.FinProgramadoUtc)))
            .ToList();
    }

    /// <inheritdoc />
    public Task<int?> ObtenerOtraSesionEnCursoAsync(int docenteId, int excluirSesionId, CancellationToken cancellationToken = default)
        => db.SesionesClase.AsNoTracking()
            .Where(s => s.Estado == EstadoSesion.EnCurso && s.Asignatura.DocenteId == docenteId && s.Id != excluirSesionId)
            .OrderBy(s => s.Id)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public void Agregar(SesionClase sesion) => db.SesionesClase.Add(sesion);

    /// <inheritdoc />
    public void AgregarAuditoria(AuditoriaSesion auditoria) => db.AuditoriaSesiones.Add(auditoria);

    /// <inheritdoc />
    public Task<int> IniciarAsync(int id, DateTime inicioRealUtc, CancellationToken cancellationToken = default)
        => db.SesionesClase
            .Where(s => s.Id == id && s.Estado == EstadoSesion.Programada)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Estado, EstadoSesion.EnCurso)
                    .SetProperty(s => s.InicioRealUtc, (DateTime?)inicioRealUtc),
                cancellationToken);

    /// <inheritdoc />
    public Task<int> FinalizarAsync(int id, DateTime finRealUtc, CancellationToken cancellationToken = default)
        => db.SesionesClase
            .Where(s => s.Id == id && s.Estado == EstadoSesion.EnCurso)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Estado, EstadoSesion.Finalizada)
                    .SetProperty(s => s.FinRealUtc, (DateTime?)finRealUtc),
                cancellationToken);

    /// <inheritdoc />
    public Task<int> CancelarAsync(int id, CancellationToken cancellationToken = default)
        => db.SesionesClase
            .Where(s => s.Id == id && s.Estado == EstadoSesion.Programada)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Estado, EstadoSesion.Cancelada), cancellationToken);

    /// <inheritdoc />
    public async Task<int> ActualizarProgramadaAsync(int id, ValoresSesionProgramada valores, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(valores);
        try
        {
            return await db.SesionesClase
                .Where(s => s.Id == id && s.Estado == EstadoSesion.Programada)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(s => s.Titulo, valores.Titulo)
                        .SetProperty(s => s.InicioProgramadoUtc, valores.InicioProgramadoUtc)
                        .SetProperty(s => s.FinProgramadoUtc, valores.FinProgramadoUtc)
                        .SetProperty(s => s.ToleranciaMinutos, valores.ToleranciaMinutos)
                        .SetProperty(s => s.PorcentajeMinimo, valores.PorcentajeMinimo)
                        .SetProperty(s => s.ParametrosPersonalizados, valores.ParametrosPersonalizados),
                    cancellationToken);
        }
        catch (Exception ex) when (EsViolacionDeUnicidad(ex))
        {
            // Índice único filtrado UX_SesionesClase_Asignatura_Inicio. El mensaje no incluye los valores.
            throw new ConflictoConcurrenteException("Ya existe una sesión no cancelada de la asignatura con el mismo inicio programado.", ex);
        }
    }

    /// <inheritdoc />
    public Task<bool> PedirBloqueoAdicionalAsync(string recurso, TimeSpan espera, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recurso);
        ArgumentOutOfRangeException.ThrowIfLessThan(espera, TimeSpan.Zero);
        if (db.Database.CurrentTransaction is null)
        {
            // Un bloqueo de dueño Transaction fuera de una transacción no protegería nada.
            throw new InvalidOperationException("El bloqueo adicional solo se puede pedir dentro de una transacción.");
        }

        var milisegundos = (int)Math.Min(espera.TotalMilliseconds, int.MaxValue);
        return BloqueoAplicacionSqlServer.PedirAsync(db, recurso, milisegundos, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> CerrarParticipacionesAbiertasAsync(int sesionId, DateTime finRealUtc, CancellationToken cancellationToken = default)
    {
        // Las abiertas que empiezan en el fin (o después) quedarían con duración cero: se eliminan, como en la
        // reconstrucción de intervalos. Las demás se cierran en FinRealUtc.
        var eliminadas = await db.Participaciones
            .Where(p => p.SesionClaseId == sesionId && p.SalidaUtc == null && p.EntradaUtc >= finRealUtc)
            .ExecuteDeleteAsync(cancellationToken);
        var cerradas = await db.Participaciones
            .Where(p => p.SesionClaseId == sesionId && p.SalidaUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.SalidaUtc, (DateTime?)finRealUtc), cancellationToken);
        return eliminadas + cerradas;
    }

    private static DateTime Utc(DateTime fecha) => DateTime.SpecifyKind(fecha, DateTimeKind.Utc);

    /// <summary>2601/2627, directa o envuelta por EF Core.</summary>
    private static bool EsViolacionDeUnicidad(Exception ex)
        => ex is SqlException { Number: 2601 or 2627 } || ex.InnerException is SqlException { Number: 2601 or 2627 };

    private static SesionDetalle Mapear(FilaSesion f)
        => new(
            f.Id,
            new AsignaturaDeSesion(f.AsignaturaId, f.Codigo, f.Nombre, f.Seccion, f.Periodo),
            f.Titulo,
            Utc(f.InicioProgramadoUtc),
            Utc(f.FinProgramadoUtc),
            FechasSql.ComoUtc(f.InicioRealUtc),
            FechasSql.ComoUtc(f.FinRealUtc),
            f.Estado,
            f.ToleranciaMinutos,
            f.PorcentajeMinimo,
            f.ParametrosPersonalizados,
            f.SerieId);

    /// <summary>Fila plana de la consulta de sesiones.</summary>
    internal sealed record FilaSesion(
        int Id,
        int AsignaturaId,
        string Codigo,
        string Nombre,
        string Seccion,
        string Periodo,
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
}

/// <summary>Implementación EF Core de <see cref="IAuditoriaSesionesRepository"/>. Nunca proyecta el correo del usuario.</summary>
internal sealed class AuditoriaSesionesRepository(AulaCheckDbContext db) : IAuditoriaSesionesRepository
{
    private static readonly Expression<Func<AuditoriaSesion, FilaAuditoria>> Fila = a => new FilaAuditoria(
        a.Id,
        a.SesionClaseId,
        a.Accion,
        a.UsuarioId,
        a.Usuario.NombreCompleto,
        a.Usuario.Rol,
        a.FechaUtc,
        a.Detalle);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AuditoriaSesionDetalle>> ListarPorSesionAsync(int sesionId, CancellationToken cancellationToken = default)
    {
        var filas = await db.AuditoriaSesiones.AsNoTracking()
            .Where(a => a.SesionClaseId == sesionId)
            .OrderBy(a => a.FechaUtc)
            .ThenBy(a => a.Id)
            .Select(Fila)
            .ToListAsync(cancellationToken);
        return filas.Select(Mapear).ToList();
    }

    /// <inheritdoc />
    public async Task<Pagina<AuditoriaSesionDetalle>> ListarAsync(FiltroAuditoriaSesiones filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var consulta = db.AuditoriaSesiones.AsNoTracking();
        if (filtro.AsignaturaId is { } asignaturaId)
        {
            consulta = consulta.Where(a => a.SesionClase.AsignaturaId == asignaturaId);
        }

        if (filtro.SesionId is { } sesionId)
        {
            consulta = consulta.Where(a => a.SesionClaseId == sesionId);
        }

        if (filtro.UsuarioId is { } usuarioId)
        {
            consulta = consulta.Where(a => a.UsuarioId == usuarioId);
        }

        if (filtro.Accion is { } accion)
        {
            consulta = consulta.Where(a => a.Accion == accion);
        }

        if (filtro.DesdeUtc is { } desde)
        {
            consulta = consulta.Where(a => a.FechaUtc >= desde);
        }

        if (filtro.HastaUtc is { } hasta)
        {
            consulta = consulta.Where(a => a.FechaUtc < hasta);
        }

        var pagina = await Listados.PaginarAsync(
            consulta,
            q => q.OrderByDescending(a => a.FechaUtc).ThenByDescending(a => a.Id),
            Fila,
            filtro.NumeroPagina,
            filtro.Tamano,
            cancellationToken);
        return new Pagina<AuditoriaSesionDetalle>(pagina.Items.Select(Mapear).ToList(), pagina.Total, pagina.NumeroPagina, pagina.Tamano);
    }

    private static AuditoriaSesionDetalle Mapear(FilaAuditoria f)
        => new(
            f.Id,
            f.SesionId,
            f.Accion,
            new UsuarioAuditoria(f.UsuarioId, f.NombreCompleto, f.Rol.ToString()),
            DateTime.SpecifyKind(f.FechaUtc, DateTimeKind.Utc),
            f.Detalle);

    /// <summary>Fila plana de la consulta de auditoría.</summary>
    internal sealed record FilaAuditoria(
        long Id,
        int SesionId,
        AccionAuditoriaSesion Accion,
        int UsuarioId,
        string NombreCompleto,
        RolUsuario Rol,
        DateTime FechaUtc,
        string? Detalle);
}
