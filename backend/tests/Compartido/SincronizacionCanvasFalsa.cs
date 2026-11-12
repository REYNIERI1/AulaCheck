using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Pruebas.Compartido;

// Fase 5: dobles EN MEMORIA (sin base de datos) de los puertos de la sincronización con Canvas. Se comparten
// (archivo enlazado) entre AulaCheck.UnitTests y AulaCheck.IntegrationTests. Ninguno conoce el simulador.

/// <summary>Bitácora <c>integracion.Sincronizaciones</c> en memoria (segura para peticiones simultáneas).</summary>
public sealed class BitacoraEnMemoria : IBitacoraSincronizaciones
{
    private readonly Lock _candado = new();
    private readonly List<RegistroSincronizacion> _filas = [];
    private int _siguienteId;

    /// <summary>Copia de las filas, por Id.</summary>
    public IReadOnlyList<RegistroSincronizacion> Filas
    {
        get
        {
            lock (_candado)
            {
                return _filas.OrderBy(f => f.Id).ToList();
            }
        }
    }

    /// <summary>Inserta una fila (dato de la prueba) y devuelve su Id.</summary>
    public int Agregar(string proveedor, string tipo, DateTime inicioUtc, ResultadoSincronizacion resultado, string? detalle, DateTime? finUtc = null)
    {
        lock (_candado)
        {
            var id = ++_siguienteId;
            _filas.Add(new RegistroSincronizacion(id, proveedor, tipo, inicioUtc, finUtc, resultado, detalle));
            return id;
        }
    }

    public RegistroSincronizacion? Buscar(int id)
    {
        lock (_candado)
        {
            return _filas.SingleOrDefault(f => f.Id == id);
        }
    }

    public Task<int> RegistrarInicioAsync(string proveedor, string tipo, DateTime inicioUtc, string detalle, CancellationToken cancellationToken = default)
        => Task.FromResult(Agregar(proveedor, tipo, inicioUtc, ResultadoSincronizacion.EnCurso, detalle));

    /// <summary>Se ejecuta antes de cada cierre (p. ej. para que "otra petición" cierre la fila primero).</summary>
    public Func<int, ResultadoSincronizacion, Task>? AntesDeCerrar { get; set; }

    /// <summary>Cierres que devolvieron <c>false</c> (la fila ya no estaba EnCurso).</summary>
    public int CierresRechazados;

    public async Task<bool> CerrarAsync(int id, ResultadoSincronizacion resultado, DateTime finUtc, string detalle, CancellationToken cancellationToken = default)
    {
        if (AntesDeCerrar is { } antes)
        {
            await antes(id, resultado);
        }

        lock (_candado)
        {
            var i = _filas.FindIndex(f => f.Id == id);
            if (i < 0 || _filas[i].Resultado != ResultadoSincronizacion.EnCurso)
            {
                Interlocked.Increment(ref CierresRechazados);
                return false;
            }

            var fila = _filas[i];
            _filas[i] = fila with { Resultado = resultado, FinUtc = finUtc < fila.InicioUtc ? fila.InicioUtc : finUtc, Detalle = detalle };
            return true;
        }
    }

    /// <summary>Cierra la fila como lo haría OTRA petición (cierre condicional).</summary>
    public bool CerrarComoOtraPeticion(int id, string detalle)
    {
        lock (_candado)
        {
            var i = _filas.FindIndex(f => f.Id == id);
            if (i < 0 || _filas[i].Resultado != ResultadoSincronizacion.EnCurso)
            {
                return false;
            }

            _filas[i] = _filas[i] with { Resultado = ResultadoSincronizacion.Fallida, FinUtc = _filas[i].InicioUtc, Detalle = detalle };
            return true;
        }
    }

    public Task<bool> EstaEnCursoAsync(int id, CancellationToken cancellationToken = default)
    {
        lock (_candado)
        {
            return Task.FromResult(_filas.Any(f => f.Id == id && f.Resultado == ResultadoSincronizacion.EnCurso));
        }
    }

    public Task<int> MarcarInterrumpidasAsync(string tipo, int excluirId, DateTime finUtc, Func<string?, string> detalle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        lock (_candado)
        {
            var n = 0;
            for (var i = 0; i < _filas.Count; i++)
            {
                var fila = _filas[i];
                if (fila.Tipo == tipo && fila.Resultado == ResultadoSincronizacion.EnCurso && fila.Id != excluirId)
                {
                    _filas[i] = fila with
                    {
                        Resultado = ResultadoSincronizacion.Fallida,
                        FinUtc = finUtc < fila.InicioUtc ? fila.InicioUtc : finUtc,
                        Detalle = detalle(fila.Detalle),
                    };
                    n++;
                }
            }

            return Task.FromResult(n);
        }
    }

    public Task<RegistroSincronizacion?> ObtenerAsync(int id, string tipo, CancellationToken cancellationToken = default)
    {
        lock (_candado)
        {
            return Task.FromResult(_filas.SingleOrDefault(f => f.Id == id && f.Tipo == tipo));
        }
    }

    public Task<Pagina<RegistroSincronizacion>> ListarAsync(string tipo, int numeroPagina, int tamano, CancellationToken cancellationToken = default)
    {
        lock (_candado)
        {
            var todas = _filas.Where(f => f.Tipo == tipo).OrderByDescending(f => f.InicioUtc).ThenByDescending(f => f.Id).ToList();
            var items = todas.Skip((numeroPagina - 1) * tamano).Take(tamano).ToList();
            return Task.FromResult(new Pagina<RegistroSincronizacion>(items, todas.Count, numeroPagina, tamano));
        }
    }
}

/// <summary>
/// Ejecución exclusiva en memoria: un semáforo sin espera hace de <c>sp_getapplock</c>. Permite forzar que el bloqueo
/// esté ocupado y retener el trabajo para provocar carreras.
/// </summary>
public sealed class EjecucionExclusivaEnMemoria : IEjecucionExclusiva
{
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    /// <summary>Si es <c>true</c>, el bloqueo siempre se niega.</summary>
    public bool ForzarOcupado { get; set; }

    /// <summary>Se espera antes de ejecutar el trabajo (con el bloqueo tomado).</summary>
    public Func<Task>? AntesDelTrabajo { get; set; }

    /// <summary>Estado que se revierte si el trabajo no se confirma (null: no se emula la transacción).</summary>
    public LectorEstadoEnMemoria? Lector { get; set; }

    /// <summary>Tras un trabajo confirmado, lo repite (reintento después de un COMMIT cuyo acuse falló).</summary>
    public bool SimularReintentoTrasCommit { get; set; }

    private void Restaurar(EstadoLocalCanvas? estado)
    {
        if (Lector is not null && estado is not null)
        {
            Lector.Estado = estado;
        }
    }

    public int Solicitudes;
    public int Negadas;
    public int Confirmadas;
    public int Revertidas;
    public string? UltimoRecurso { get; private set; }

    public async Task<EjecucionExclusiva<T>> EjecutarAsync<T>(string recurso, Func<CancellationToken, Task<TrabajoExclusivo<T>>> trabajo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        Interlocked.Increment(ref Solicitudes);
        UltimoRecurso = recurso;
        if (ForzarOcupado || !await _semaforo.WaitAsync(0, cancellationToken))
        {
            Interlocked.Increment(ref Negadas);
            return new EjecucionExclusiva<T>(false, default);
        }

        // "Transacción" del estado en memoria: si el trabajo no se confirma o lanza, el estado vuelve al anterior.
        var estadoAntes = Lector?.Estado;
        try
        {
            if (AntesDelTrabajo is { } antes)
            {
                await antes();
            }

            var resultado = await trabajo(cancellationToken);
            if (resultado.Confirmar)
            {
                Interlocked.Increment(ref Confirmadas);
                if (SimularReintentoTrasCommit)
                {
                    // Como la estrategia de reintentos real: el COMMIT se hizo, pero falló su acuse y se repite el
                    // trabajo completo en un intento nuevo.
                    resultado = await trabajo(cancellationToken);
                    if (!resultado.Confirmar)
                    {
                        Interlocked.Increment(ref Revertidas);
                    }
                }
            }
            else
            {
                Interlocked.Increment(ref Revertidas);
                Restaurar(estadoAntes);
            }

            return new EjecucionExclusiva<T>(true, resultado.Valor);
        }
        catch
        {
            Interlocked.Increment(ref Revertidas);
            Restaurar(estadoAntes);
            throw;
        }
        finally
        {
            _semaforo.Release();
        }
    }
}

/// <summary>Lector del estado local en memoria. Si el aplicador falso aplica los planes, el estado avanza.</summary>
public sealed class LectorEstadoEnMemoria : ILectorEstadoLocalCanvas
{
    private readonly Lock _candado = new();
    private EstadoLocalCanvas _estado;

    public LectorEstadoEnMemoria(EstadoLocalCanvas? estado = null) => _estado = estado ?? EstadoLocalCanvas.Vacio;

    public EstadoLocalCanvas Estado
    {
        get
        {
            lock (_candado)
            {
                return _estado;
            }
        }

        set
        {
            lock (_candado)
            {
                _estado = value;
            }
        }
    }

    public List<ConsultaEstadoLocalCanvas> Consultas { get; } = [];

    public Task<EstadoLocalCanvas> LeerAsync(ConsultaEstadoLocalCanvas consulta, CancellationToken cancellationToken = default)
    {
        lock (_candado)
        {
            Consultas.Add(consulta);
            return Task.FromResult(_estado);
        }
    }
}

/// <summary>Aplicador falso: registra los planes y, si <see cref="Lector"/> no es null, aplica el plan a su estado.</summary>
public sealed class AplicadorEnMemoria(LectorEstadoEnMemoria? lector = null) : IAplicadorSincronizacionCanvas
{
    public LectorEstadoEnMemoria? Lector { get; } = lector;

    public List<(PlanSincronizacion Plan, string Proveedor, DateTime Ahora)> Llamadas { get; } = [];

    /// <summary>Excepción que se lanza al aplicar (simula un fallo de la base).</summary>
    public Exception? Excepcion { get; set; }

    public Task AplicarAsync(PlanSincronizacion plan, string proveedor, DateTime ahoraUtc, CancellationToken cancellationToken = default)
    {
        lock (Llamadas)
        {
            Llamadas.Add((plan, proveedor, ahoraUtc));
        }

        if (Excepcion is not null)
        {
            throw Excepcion;
        }

        if (Lector is not null)
        {
            Lector.Estado = EstadoCanvasEnMemoria.Aplicar(Lector.Estado, plan, proveedor);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Proveedor de Canvas FALSO (no es el simulador): devuelve la instantánea que fija la prueba.</summary>
public sealed class ProveedorCanvasFalso(string nombre, Func<string, CancellationToken, Task<InstantaneaCanvas>> obtener) : ICanvasProvider
{
    public ProveedorCanvasFalso(string nombre, InstantaneaCanvas instantanea)
        : this(nombre, (_, _) => Task.FromResult(instantanea))
    {
    }

    public string Proveedor { get; } = nombre;

    public List<string> Periodos { get; } = [];

    public Task<InstantaneaCanvas> ObtenerInstantaneaAsync(string periodo, CancellationToken ct)
    {
        lock (Periodos)
        {
            Periodos.Add(periodo);
        }

        return obtener(periodo, ct);
    }
}

/// <summary>Aplicación pura de un plan a un estado local (imita lo que hace el aplicador EF Core).</summary>
public static class EstadoCanvasEnMemoria
{
    public static EstadoLocalCanvas Aplicar(EstadoLocalCanvas estado, PlanSincronizacion plan, string proveedor)
    {
        ArgumentNullException.ThrowIfNull(estado);
        ArgumentNullException.ThrowIfNull(plan);
        var vinculos = estado.Vinculos.ToList();
        var asignaturas = estado.Asignaturas.ToList();
        var estudiantes = estado.Estudiantes.ToList();
        var matriculas = estado.Matriculas.ToList();
        var docentes = estado.Docentes.ToDictionary(d => d.Id);
        var idAsignatura = asignaturas.Select(a => a.Id).DefaultIfEmpty(0).Max();
        var idEstudiante = estudiantes.Select(e => e.Id).DefaultIfEmpty(0).Max();
        var idMatricula = matriculas.Select(m => m.Id).DefaultIfEmpty(0).Max();
        var comparador = StringComparer.OrdinalIgnoreCase;

        var nuevasAsignaturas = new Dictionary<string, int>(comparador);
        foreach (var a in plan.AsignaturasNuevas)
        {
            var id = ++idAsignatura;
            asignaturas.Add(new AsignaturaLocal(id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, true, docentes[a.DocenteId].Email));
            vinculos.Add(new VinculoLocal(TipoEntidadExterna.Asignatura, id, a.IdExterno));
            nuevasAsignaturas[a.IdExterno] = id;
        }

        var nuevosEstudiantes = new Dictionary<string, int>(comparador);
        foreach (var e in plan.EstudiantesNuevos)
        {
            var id = ++idEstudiante;
            estudiantes.Add(new EstudianteLocal(id, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, true));
            vinculos.Add(new VinculoLocal(TipoEntidadExterna.Estudiante, id, e.IdExterno));
            nuevosEstudiantes[e.IdExterno] = id;
        }

        vinculos.AddRange(plan.VinculosNuevos.Select(v => new VinculoLocal(v.Tipo, v.EntidadId, v.IdExterno)));

        foreach (var m in plan.MatriculasNuevas)
        {
            var asignaturaId = m.Asignatura.Id ?? nuevasAsignaturas[m.Asignatura.IdExternoNuevo!];
            var estudianteId = m.Estudiante.Id ?? nuevosEstudiantes[m.Estudiante.IdExternoNuevo!];
            if (matriculas.Any(x => x.AsignaturaId == asignaturaId && x.EstudianteId == estudianteId))
            {
                throw new InvalidOperationException("El plan crea una matrícula duplicada (violaría UX_Matriculas).");
            }

            var id = ++idMatricula;
            matriculas.Add(new MatriculaLocal(id, asignaturaId, estudianteId, EstadoMatricula.Activa, m.IdExternoInscripcion));
            vinculos.Add(new VinculoLocal(TipoEntidadExterna.Matricula, id, m.IdExternoInscripcion));
        }

        for (var i = 0; i < matriculas.Count; i++)
        {
            if (plan.MatriculasARetirar.Contains(matriculas[i].Id))
            {
                matriculas[i] = matriculas[i] with { Estado = EstadoMatricula.Retirada };
            }
            else if (plan.MatriculasAReactivar.Contains(matriculas[i].Id))
            {
                matriculas[i] = matriculas[i] with { Estado = EstadoMatricula.Activa };
            }
        }

        // Unicidad de los vínculos, como los índices UX de VinculosExternos.
        if (vinculos.GroupBy(v => (v.Tipo, v.IdExterno.ToUpperInvariant())).Any(g => g.Count() > 1)
            || vinculos.GroupBy(v => (v.Tipo, v.EntidadId)).Any(g => g.Count() > 1))
        {
            throw new InvalidOperationException($"El plan de {proveedor} duplica un vínculo externo.");
        }

        return new EstadoLocalCanvas(vinculos, asignaturas, estado.Docentes, estudiantes, matriculas);
    }

    /// <summary>
    /// Estado local equivalente a la base demo (DemoDataSeeder) para una instantánea del periodo 2026-III: los cursos
    /// 1001–1003 son las asignaturas 1–3; los usuarios 2001–2010, los estudiantes 1–10 (2010 con el nombre local
    /// "[DEMO] Jorge Martínez Ruiz"); las inscripciones 4001–4022, las 22 matrículas MANUALES (sin vínculo Matricula).
    /// </summary>
    public static EstadoLocalCanvas Demo(InstantaneaCanvas instantanea)
    {
        ArgumentNullException.ThrowIfNull(instantanea);
        var docentes = new List<DocenteLocal> { new(1, "docente01@demo.aulacheck.test"), new(2, "docente02@demo.aulacheck.test") };
        var vinculos = new List<VinculoLocal>();
        var asignaturas = new List<AsignaturaLocal>();
        var cursos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i <= 3; i++)
        {
            var c = instantanea.Cursos.Single(x => x.IdExterno == $"SIM-CANVAS-COURSE-100{i}");
            asignaturas.Add(new AsignaturaLocal(i, c.Codigo, c.Nombre, c.Seccion, c.Periodo, true, c.EmailDocente));
            vinculos.Add(new VinculoLocal(TipoEntidadExterna.Asignatura, i, c.IdExterno));
            cursos[c.IdExterno] = i;
        }

        var estudiantes = new List<EstudianteLocal>();
        var usuarios = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i <= 10; i++)
        {
            var u = instantanea.Estudiantes.Single(x => x.IdExterno == $"SIM-CANVAS-USER-{2000 + i}");
            var nombre = i == 10 ? "[DEMO] Jorge Martínez Ruiz" : u.NombreCompleto;
            estudiantes.Add(new EstudianteLocal(i, u.NumeroCuenta, nombre, u.EmailInstitucional, true));
            vinculos.Add(new VinculoLocal(TipoEntidadExterna.Estudiante, i, u.IdExterno));
            usuarios[u.IdExterno] = i;
        }

        var matriculas = new List<MatriculaLocal>();
        for (var n = 4001; n <= 4022; n++)
        {
            var ins = instantanea.Inscripciones.SingleOrDefault(x => x.IdExterno == $"SIM-CANVAS-ENR-{n}")
                ?? Demo2026III.Inscripcion(n);
            matriculas.Add(new MatriculaLocal(n - 4000, cursos[ins.IdCursoExterno], usuarios[ins.IdEstudianteExterno], EstadoMatricula.Activa, null));
        }

        return new EstadoLocalCanvas(vinculos, asignaturas, docentes, estudiantes, matriculas);
    }
}

/// <summary>Las 22 inscripciones demo (4001–4022) del periodo por defecto, por si un escenario no trae alguna.</summary>
public static class Demo2026III
{
    public static InscripcionExterna Inscripcion(int n)
    {
        var (curso, usuario) = n switch
        {
            >= 4001 and <= 4009 => (1001, 2000 + (n - 4000)),
            >= 4010 and <= 4014 => (1002, 2000 + (n - 4009)),
            4015 => (1002, 2010),
            >= 4016 and <= 4022 => (1003, 2004 + (n - 4016)),
            _ => throw new ArgumentOutOfRangeException(nameof(n)),
        };
        return new InscripcionExterna($"SIM-CANVAS-ENR-{n}", $"SIM-CANVAS-COURSE-{curso}", $"SIM-CANVAS-USER-{usuario}", true);
    }
}
