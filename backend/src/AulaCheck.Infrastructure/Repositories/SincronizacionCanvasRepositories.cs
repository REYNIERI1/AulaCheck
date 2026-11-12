using System.Data;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>Utilidades para consultar listas grandes en lotes (lejos del límite de 2100 parámetros de SQL Server).</summary>
internal static class Lotes
{
    /// <summary>Tamaño de cada lote.</summary>
    public const int Tamano = 500;

    /// <summary>Divide los valores en lotes.</summary>
    public static IEnumerable<List<T>> Dividir<T>(IEnumerable<T> valores) => valores.Chunk(Tamano).Select(l => l.ToList());
}

/// <summary>Implementación EF Core de <see cref="IBitacoraSincronizaciones"/>.</summary>
internal sealed class BitacoraSincronizaciones(AulaCheckDbContext db) : IBitacoraSincronizaciones
{
    /// <inheritdoc />
    public async Task<int> RegistrarInicioAsync(string proveedor, string tipo, DateTime inicioUtc, string detalle, CancellationToken cancellationToken = default)
    {
        var sincronizacion = new Sincronizacion(proveedor, tipo, inicioUtc);
        sincronizacion.RegistrarDetalle(detalle);
        db.Sincronizaciones.Add(sincronizacion);
        await db.SaveChangesAsync(cancellationToken);

        // Se deja de rastrear: los cierres siempre leen el estado actual de la base.
        db.Entry(sincronizacion).State = EntityState.Detached;
        return sincronizacion.Id;
    }

    /// <inheritdoc />
    /// <remarks>
    /// UPDATE condicional (<c>WHERE Id = @id AND Resultado = N'EnCurso'</c>) con <c>ExecuteUpdateAsync</c>: si dos
    /// cierres compiten, solo uno afecta a la fila y el otro devuelve <c>false</c>, sin pisarlo. No pasa por el change
    /// tracker y usa la transacción actual del contexto si la hay (el cierre <c>Exitosa</c> va dentro de la
    /// transacción de los cambios). Aplica las mismas reglas que <see cref="Sincronizacion"/>: el fin nunca es anterior
    /// al inicio (se calcula en SQL) y el detalle se recorta (obligatorio si es <c>Fallida</c>).
    /// </remarks>
    public async Task<bool> CerrarAsync(int id, ResultadoSincronizacion resultado, DateTime finUtc, string detalle, CancellationToken cancellationToken = default)
    {
        if (resultado == ResultadoSincronizacion.EnCurso)
        {
            throw new ArgumentOutOfRangeException(nameof(resultado), "Un cierre debe ser Exitosa o Fallida.");
        }

        var detalleNormalizado = string.IsNullOrWhiteSpace(detalle) ? null : detalle.Trim();
        if (resultado == ResultadoSincronizacion.Fallida && detalleNormalizado is null)
        {
            throw new ArgumentException("El detalle es obligatorio en un cierre Fallida.", nameof(detalle));
        }

        var afectadas = await db.Sincronizaciones
            .Where(s => s.Id == id && s.Resultado == ResultadoSincronizacion.EnCurso)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Resultado, resultado)
                    .SetProperty(s => s.FinUtc, s => s.InicioUtc > finUtc ? s.InicioUtc : finUtc)
                    .SetProperty(s => s.Detalle, detalleNormalizado),
                cancellationToken);

        // Una instancia rastreada quedaría con valores viejos y un SaveChanges posterior podría reescribir la fila.
        DejarDeRastrear(id);
        return afectadas > 0;
    }

    /// <inheritdoc />
    public Task<bool> EstaEnCursoAsync(int id, CancellationToken cancellationToken = default)
        => db.Sincronizaciones.AsNoTracking().AnyAsync(s => s.Id == id && s.Resultado == ResultadoSincronizacion.EnCurso, cancellationToken);

    /// <inheritdoc />
    public async Task<int> MarcarInterrumpidasAsync(
        string tipo,
        int excluirId,
        DateTime finUtc,
        Func<string?, string> detalle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detalle);

        // El detalle nuevo se calcula en C# a partir del anterior, así que primero se leen las candidatas (sin rastreo)
        // y luego cada una se cierra con el mismo UPDATE condicional de CerrarAsync: si otra petición la cerró entre
        // la lectura y el UPDATE, no se pisa ni se cuenta. Normalmente hay 0 o 1 candidatas.
        var enCurso = await db.Sincronizaciones.AsNoTracking()
            .Where(s => s.Tipo == tipo && s.Resultado == ResultadoSincronizacion.EnCurso && s.Id != excluirId)
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Detalle })
            .ToListAsync(cancellationToken);

        var marcadas = 0;
        foreach (var candidata in enCurso)
        {
            if (await CerrarAsync(candidata.Id, ResultadoSincronizacion.Fallida, finUtc, detalle(candidata.Detalle), cancellationToken))
            {
                marcadas++;
            }
        }

        return marcadas;
    }

    /// <inheritdoc />
    public Task<RegistroSincronizacion?> ObtenerAsync(int id, string tipo, CancellationToken cancellationToken = default)
        => db.Sincronizaciones.AsNoTracking()
            .Where(s => s.Id == id && s.Tipo == tipo)
            .Select(s => new RegistroSincronizacion(s.Id, s.Proveedor, s.Tipo, s.InicioUtc, s.FinUtc, s.Resultado, s.Detalle))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<Pagina<RegistroSincronizacion>> ListarAsync(string tipo, int numeroPagina, int tamano, CancellationToken cancellationToken = default)
        => Listados.PaginarAsync(
            db.Sincronizaciones.AsNoTracking().Where(s => s.Tipo == tipo),
            q => q.OrderByDescending(s => s.InicioUtc).ThenByDescending(s => s.Id),
            s => new RegistroSincronizacion(s.Id, s.Proveedor, s.Tipo, s.InicioUtc, s.FinUtc, s.Resultado, s.Detalle),
            numeroPagina,
            tamano,
            cancellationToken);

    /// <summary>
    /// Deja de rastrear la fila si el contexto la tenía (con valores ya desactualizados por el UPDATE directo). Así no
    /// queda desincronizada ni se vuelve a guardar en un <c>SaveChanges</c> posterior; las lecturas siguientes van a
    /// la base (todas son sin rastreo).
    /// </summary>
    private void DejarDeRastrear(int id)
    {
        var rastreada = db.Sincronizaciones.Local.FirstOrDefault(s => s.Id == id);
        if (rastreada is not null)
        {
            db.Entry(rastreada).State = EntityState.Detached;
        }
    }
}

/// <summary>
/// Implementación EF Core de <see cref="ILectorEstadoLocalCanvas"/>: un número fijo de consultas en lotes, sin
/// consultas por elemento (N+1). Todo sin rastreo.
/// </summary>
internal sealed class LectorEstadoLocalCanvas(AulaCheckDbContext db) : ILectorEstadoLocalCanvas
{
    /// <inheritdoc />
    public async Task<EstadoLocalCanvas> LeerAsync(ConsultaEstadoLocalCanvas consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var proveedor = consulta.Proveedor;
        var vinculos = new Dictionary<(TipoEntidadExterna, int), VinculoLocal>();

        // 1. Vínculos de asignaturas y estudiantes por identificador externo de la instantánea.
        await AgregarVinculosPorIdExternoAsync(vinculos, proveedor, TipoEntidadExterna.Asignatura, consulta.IdsCursos, cancellationToken);
        await AgregarVinculosPorIdExternoAsync(vinculos, proveedor, TipoEntidadExterna.Estudiante, consulta.IdsEstudiantes, cancellationToken);

        // 2. Asignaturas: las vinculadas y las del periodo con un código de la instantánea.
        var asignaturas = new Dictionary<int, AsignaturaLocal>();
        var idsAsignaturasVinculadas = vinculos.Values.Where(v => v.Tipo == TipoEntidadExterna.Asignatura).Select(v => v.EntidadId).ToList();
        foreach (var lote in Lotes.Dividir(idsAsignaturasVinculadas))
        {
            AgregarAsignaturas(asignaturas, await ProyectarAsignaturas(db.Asignaturas.Where(a => lote.Contains(a.Id))).ToListAsync(cancellationToken));
        }

        var periodo = consulta.Periodo;
        foreach (var lote in Lotes.Dividir(consulta.CodigosCursos))
        {
            AgregarAsignaturas(asignaturas, await ProyectarAsignaturas(db.Asignaturas.Where(a => a.Periodo == periodo && lote.Contains(a.Codigo))).ToListAsync(cancellationToken));
        }

        // 3. Docentes por correo de su usuario.
        var docentes = new List<DocenteLocal>();
        foreach (var lote in Lotes.Dividir(consulta.EmailsDocentes))
        {
            docentes.AddRange(await db.Docentes.AsNoTracking()
                .Where(d => lote.Contains(d.Usuario.Email))
                .Select(d => new DocenteLocal(d.Id, d.Usuario.Email))
                .ToListAsync(cancellationToken));
        }

        // 4. Estudiantes: los vinculados y los que coinciden por número de cuenta o correo.
        var estudiantes = new Dictionary<int, EstudianteLocal>();
        var idsEstudiantesVinculados = vinculos.Values.Where(v => v.Tipo == TipoEntidadExterna.Estudiante).Select(v => v.EntidadId).ToList();
        foreach (var lote in Lotes.Dividir(idsEstudiantesVinculados))
        {
            AgregarEstudiantes(estudiantes, await ProyectarEstudiantes(db.Estudiantes.Where(e => lote.Contains(e.Id))).ToListAsync(cancellationToken));
        }

        foreach (var lote in Lotes.Dividir(consulta.NumerosCuenta))
        {
            AgregarEstudiantes(estudiantes, await ProyectarEstudiantes(db.Estudiantes.Where(e => lote.Contains(e.NumeroCuenta))).ToListAsync(cancellationToken));
        }

        foreach (var lote in Lotes.Dividir(consulta.EmailsEstudiantes))
        {
            AgregarEstudiantes(estudiantes, await ProyectarEstudiantes(db.Estudiantes.Where(e => lote.Contains(e.EmailInstitucional))).ToListAsync(cancellationToken));
        }

        // 5. Vínculos de las entidades cargadas (para saber si ya están vinculadas con otro identificador externo).
        await AgregarVinculosPorEntidadAsync(vinculos, proveedor, TipoEntidadExterna.Asignatura, asignaturas.Keys, cancellationToken);
        await AgregarVinculosPorEntidadAsync(vinculos, proveedor, TipoEntidadExterna.Estudiante, estudiantes.Keys, cancellationToken);

        // 6. Vínculos de matrículas por identificador externo de las inscripciones.
        await AgregarVinculosPorIdExternoAsync(vinculos, proveedor, TipoEntidadExterna.Matricula, consulta.IdsInscripciones, cancellationToken);

        // 7. Matrículas de las asignaturas cargadas, con el identificador externo de su vínculo (administradas).
        var matriculas = new List<MatriculaLocal>();
        foreach (var lote in Lotes.Dividir(asignaturas.Keys))
        {
            matriculas.AddRange(await db.Matriculas.AsNoTracking()
                .Where(m => lote.Contains(m.AsignaturaId))
                .Select(m => new MatriculaLocal(
                    m.Id,
                    m.AsignaturaId,
                    m.EstudianteId,
                    m.Estado,
                    db.VinculosExternos
                        .Where(v => v.Proveedor == proveedor && v.TipoEntidad == TipoEntidadExterna.Matricula && v.EntidadId == m.Id)
                        .Select(v => v.IdExterno)
                        .FirstOrDefault()))
                .ToListAsync(cancellationToken));
        }

        return new EstadoLocalCanvas(
            vinculos.Values.ToList(),
            asignaturas.Values.ToList(),
            docentes,
            estudiantes.Values.ToList(),
            matriculas);
    }

    private static IQueryable<AsignaturaLocal> ProyectarAsignaturas(IQueryable<Asignatura> consulta)
        => consulta.AsNoTracking().Select(a => new AsignaturaLocal(a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.Activa, a.Docente.Usuario.Email));

    private static IQueryable<EstudianteLocal> ProyectarEstudiantes(IQueryable<Estudiante> consulta)
        => consulta.AsNoTracking().Select(e => new EstudianteLocal(e.Id, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, e.Activo));

    private static void AgregarAsignaturas(Dictionary<int, AsignaturaLocal> destino, List<AsignaturaLocal> filas)
    {
        foreach (var fila in filas)
        {
            destino.TryAdd(fila.Id, fila);
        }
    }

    private static void AgregarEstudiantes(Dictionary<int, EstudianteLocal> destino, List<EstudianteLocal> filas)
    {
        foreach (var fila in filas)
        {
            destino.TryAdd(fila.Id, fila);
        }
    }

    private async Task AgregarVinculosPorIdExternoAsync(
        Dictionary<(TipoEntidadExterna, int), VinculoLocal> destino,
        string proveedor,
        TipoEntidadExterna tipo,
        IEnumerable<string> idsExternos,
        CancellationToken cancellationToken)
    {
        foreach (var lote in Lotes.Dividir(idsExternos))
        {
            var filas = await db.VinculosExternos.AsNoTracking()
                .Where(v => v.Proveedor == proveedor && v.TipoEntidad == tipo && lote.Contains(v.IdExterno))
                .Select(v => new VinculoLocal(v.TipoEntidad, v.EntidadId, v.IdExterno))
                .ToListAsync(cancellationToken);
            foreach (var fila in filas)
            {
                destino.TryAdd((fila.Tipo, fila.EntidadId), fila);
            }
        }
    }

    private async Task AgregarVinculosPorEntidadAsync(
        Dictionary<(TipoEntidadExterna, int), VinculoLocal> destino,
        string proveedor,
        TipoEntidadExterna tipo,
        IEnumerable<int> entidades,
        CancellationToken cancellationToken)
    {
        var pendientes = entidades.Where(id => !destino.ContainsKey((tipo, id))).ToList();
        foreach (var lote in Lotes.Dividir(pendientes))
        {
            var filas = await db.VinculosExternos.AsNoTracking()
                .Where(v => v.Proveedor == proveedor && v.TipoEntidad == tipo && lote.Contains(v.EntidadId))
                .Select(v => new VinculoLocal(v.TipoEntidad, v.EntidadId, v.IdExterno))
                .ToListAsync(cancellationToken);
            foreach (var fila in filas)
            {
                destino.TryAdd((fila.Tipo, fila.EntidadId), fila);
            }
        }
    }
}

/// <summary>
/// Implementación EF Core de <see cref="IAplicadorSincronizacionCanvas"/>. Debe ejecutarse dentro de la transacción
/// de <see cref="EjecucionExclusivaSqlServer"/>: un guardado con todos los cambios académicos y otro con los vínculos
/// nuevos (necesitan los Id generados).
/// </summary>
internal sealed class AplicadorSincronizacionCanvas(AulaCheckDbContext db) : IAplicadorSincronizacionCanvas
{
    /// <inheritdoc />
    public async Task AplicarAsync(PlanSincronizacion plan, string proveedor, DateTime ahoraUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var comparador = StringComparer.OrdinalIgnoreCase;

        var asignaturasNuevas = new Dictionary<string, Asignatura>(comparador);
        foreach (var a in plan.AsignaturasNuevas)
        {
            var asignatura = new Asignatura(a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId);
            db.Asignaturas.Add(asignatura);
            asignaturasNuevas[a.IdExterno] = asignatura;
        }

        var estudiantesNuevos = new Dictionary<string, Estudiante>(comparador);
        foreach (var e in plan.EstudiantesNuevos)
        {
            var estudiante = new Estudiante(e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional);
            db.Estudiantes.Add(estudiante);
            estudiantesNuevos[e.IdExterno] = estudiante;
        }

        var matriculasNuevas = new List<(string IdExterno, Matricula Matricula)>();
        foreach (var m in plan.MatriculasNuevas)
        {
            var matricula = new Matricula(m.Asignatura.Id ?? 0, m.Estudiante.Id ?? 0, ahoraUtc);
            db.Matriculas.Add(matricula);

            // Si la asignatura o el estudiante son nuevos, EF Core toma la clave de la navegación al guardar.
            if (m.Asignatura.Id is null)
            {
                db.Entry(matricula).Reference(x => x.Asignatura).CurrentValue = asignaturasNuevas[m.Asignatura.IdExternoNuevo!];
            }

            if (m.Estudiante.Id is null)
            {
                db.Entry(matricula).Reference(x => x.Estudiante).CurrentValue = estudiantesNuevos[m.Estudiante.IdExternoNuevo!];
            }

            matriculasNuevas.Add((m.IdExternoInscripcion, matricula));
        }

        // Retiros y reactivaciones: se cargan rastreadas en lotes y se cambian con el dominio.
        var retirar = plan.MatriculasARetirar.ToHashSet();
        var reactivar = plan.MatriculasAReactivar.ToHashSet();
        foreach (var lote in Lotes.Dividir(retirar.Concat(reactivar).Distinct()))
        {
            var existentes = await db.Matriculas.Where(m => lote.Contains(m.Id)).ToListAsync(cancellationToken);
            foreach (var matricula in existentes)
            {
                if (retirar.Contains(matricula.Id))
                {
                    matricula.Retirar();
                }
                else
                {
                    matricula.Reactivar();
                }
            }
        }

        // Guardado 1: todos los cambios académicos.
        await GuardarAsync(cancellationToken);

        // Guardado 2: los vínculos (de entidades existentes y de las recién creadas, ya con Id).
        foreach (var v in plan.VinculosNuevos)
        {
            db.VinculosExternos.Add(new VinculoExterno(proveedor, v.Tipo, v.EntidadId, v.IdExterno));
        }

        foreach (var (idExterno, asignatura) in asignaturasNuevas)
        {
            db.VinculosExternos.Add(new VinculoExterno(proveedor, TipoEntidadExterna.Asignatura, asignatura.Id, idExterno));
        }

        foreach (var (idExterno, estudiante) in estudiantesNuevos)
        {
            db.VinculosExternos.Add(new VinculoExterno(proveedor, TipoEntidadExterna.Estudiante, estudiante.Id, idExterno));
        }

        foreach (var (idExterno, matricula) in matriculasNuevas)
        {
            // El vínculo Matricula marca la matrícula como administrada por la sincronización.
            db.VinculosExternos.Add(new VinculoExterno(proveedor, TipoEntidadExterna.Matricula, matricula.Id, idExterno));
        }

        await GuardarAsync(cancellationToken);
    }

    /// <summary>
    /// Guarda y traduce los rechazos de la base. Las excepciones nuevas no conservan la original, cuyo mensaje puede
    /// incluir el valor duplicado (dato personal) o nombres internos del esquema.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Unicidad (2601/2627) y clave foránea (547 sobre una restricción <c>FK_</c>): una edición manual simultánea
    /// (p. ej. se dio de alta el mismo estudiante o se borró un docente) → <see cref="ConflictoConcurrenteException"/>
    /// (<c>CONFLICTO_CONCURRENTE</c>).</item>
    /// <item>CHECK (547 sobre otra restricción, <c>CK_</c>): no es una carrera sino un dato que el dominio debió
    /// rechazar → <see cref="InvalidOperationException"/> con un mensaje genérico, que el servicio registra como
    /// <c>ERROR_INESPERADO</c>.</item>
    /// </list>
    /// </remarks>
    private async Task GuardarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictoConcurrenteException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflictoConcurrenteException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 } sql && EsClaveForanea(sql))
        {
            throw new ConflictoConcurrenteException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 })
        {
            throw new InvalidOperationException("La base rechazó los cambios de la sincronización por una restricción de datos.");
        }
    }

    /// <summary>
    /// Indica si un error 547 corresponde a una clave foránea. Todas las claves foráneas del esquema se llaman
    /// <c>FK_*</c> y los CHECK <c>CK_*</c>; el nombre aparece entre comillas en el mensaje, sea cual sea el idioma
    /// del servidor. Como respaldo se busca la frase <c>FOREIGN KEY</c>/<c>REFERENCE</c> (igual en inglés y español).
    /// </summary>
    private static bool EsClaveForanea(SqlException ex)
    {
        var mensaje = ex.Message;
        if (mensaje.Contains("\"CK_", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return mensaje.Contains("\"FK_", StringComparison.OrdinalIgnoreCase)
            || mensaje.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase)
            || mensaje.Contains("REFERENCE", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Implementación de <see cref="IEjecucionExclusiva"/> con SQL Server: transacción manual dentro de la estrategia de
/// ejecución (necesario con <c>EnableRetryOnFailure</c>) y <c>sp_getapplock</c> exclusivo, sin espera, ligado a la
/// transacción (se libera al confirmar o revertir).
/// </summary>
internal sealed class EjecucionExclusivaSqlServer(AulaCheckDbContext db) : IEjecucionExclusiva
{
    /// <inheritdoc />
    public async Task<EjecucionExclusiva<T>> EjecutarAsync<T>(
        string recurso,
        Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recurso);
        ArgumentNullException.ThrowIfNull(trabajo);

        var estrategia = db.Database.CreateExecutionStrategy();
        try
        {
            return await estrategia.ExecuteAsync(
                async ct =>
                {
                    // Cada intento empieza sin entidades rastreadas de un intento anterior.
                    db.ChangeTracker.Clear();
                    await using var transaccion = await db.Database.BeginTransactionAsync(ct);
                    if (!await PedirBloqueoAsync(recurso, ct))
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
    /// <c>sp_getapplock</c> con todos sus argumentos como parámetros. Devuelve <c>true</c> si se concedió (0 o 1) y
    /// <c>false</c> si otro proceso lo tiene (-1, tiempo agotado con espera 0; -2 cancelado; -3 interbloqueo).
    /// </summary>
    /// <exception cref="InvalidOperationException">Si SQL Server devuelve un error de parámetros (-999).</exception>
    private async Task<bool> PedirBloqueoAsync(string recurso, CancellationToken cancellationToken)
    {
        var pResultado = new SqlParameter("@Resultado", SqlDbType.Int) { Direction = ParameterDirection.Output };
        var parametros = new object[]
        {
            pResultado,
            new SqlParameter("@Recurso", SqlDbType.NVarChar, 255) { Value = recurso },
            new SqlParameter("@Modo", SqlDbType.VarChar, 32) { Value = "Exclusive" },
            new SqlParameter("@Dueno", SqlDbType.VarChar, 32) { Value = "Transaction" },
            new SqlParameter("@Espera", SqlDbType.Int) { Value = 0 },
        };

        await db.Database.ExecuteSqlRawAsync(
            "EXEC @Resultado = sp_getapplock @Resource = @Recurso, @LockMode = @Modo, @LockOwner = @Dueno, @LockTimeout = @Espera;",
            parametros,
            cancellationToken);

        var codigo = pResultado.Value is int valor ? valor : -999;
        if (codigo == -999)
        {
            throw new InvalidOperationException("No se pudo solicitar el bloqueo de la sincronización.");
        }

        return codigo >= 0;
    }
}
