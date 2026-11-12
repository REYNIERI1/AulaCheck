using System.Reflection;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Pruebas.Compartido;

/// <summary>
/// Almacén EN MEMORIA (sin base de datos) de la gestión académica de la Fase 4 (parte B): docentes, asignaturas,
/// estudiantes, matrículas y las dependencias que bloquean un borrado. Se comparte (archivo enlazado) entre
/// AulaCheck.UnitTests y AulaCheck.IntegrationTests.
/// <para>
/// Imita la semántica de EF Core que usan los servicios: cada <see cref="UnidadAcademicaEnMemoria"/> (una por
/// petición) entrega COPIAS rastreadas; los cambios solo llegan al almacén con <c>GuardarCambiosAsync</c>, que
/// comprueba las mismas restricciones que la base (únicas → <see cref="ResultadoGuardado.Duplicado"/>, FK →
/// <see cref="ResultadoGuardado.ReferenciaInvalida"/>, fila borrada → <see cref="ResultadoGuardado.RegistroInexistente"/>).
/// Si no se guarda, los cambios en memoria se pierden, igual que al descartar el DbContext.
/// </para>
/// </summary>
public sealed class AcademicoEnMemoria
{
    private static readonly PropertyInfo IdProperty = typeof(Entity<int>).GetProperty(nameof(Entity.Id))!;
    private static readonly PropertyInfo UsuarioDeEstudiante = typeof(Estudiante).GetProperty(nameof(Estudiante.Usuario))!;
    private static readonly PropertyInfo ActivoDeUsuario = typeof(Usuario).GetProperty(nameof(Usuario.Activo))!;
    private static readonly MethodInfo Clonador = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private int _siguienteAsignatura = 1000;
    private int _siguienteEstudiante = 5000;

    /// <summary>Candado de todas las operaciones (las pruebas de la API hacen peticiones simultáneas).</summary>
    public Lock Candado { get; } = new();

    public List<DocenteDetalle> Docentes { get; } = [];

    public Dictionary<int, Asignatura> Asignaturas { get; } = [];

    public Dictionary<int, Estudiante> Estudiantes { get; } = [];

    public Dictionary<(int AsignaturaId, int EstudianteId), Matricula> Matriculas { get; } = [];

    /// <summary>Usuarios originales vinculados a estudiantes (al guardar se les copia el estado Activo).</summary>
    public Dictionary<int, Usuario> Usuarios { get; } = [];

    /// <summary>Asignaturas con sesiones de clase.</summary>
    public HashSet<int> AsignaturasConSesiones { get; } = [];

    /// <summary>Asignaturas con vínculos externos.</summary>
    public HashSet<int> AsignaturasConVinculos { get; } = [];

    public HashSet<int> EstudiantesConParticipaciones { get; } = [];

    public HashSet<int> EstudiantesConAsistencias { get; } = [];

    public HashSet<int> EstudiantesConEventos { get; } = [];

    public HashSet<int> EstudiantesConVinculos { get; } = [];

    /// <summary>Registro de las llamadas de todas las unidades, en orden (nombre del método y argumentos).</summary>
    public List<string> Llamadas { get; } = [];

    /// <summary>Resultados forzados para los próximos <c>GuardarCambiosAsync</c> (simula una carrera con otra petición).</summary>
    public Queue<ResultadoGuardado> GuardadosForzados { get; } = new();

    /// <summary>Acción que se ejecuta al comienzo de cada <c>GuardarCambiosAsync</c> (p. ej. para insertar un duplicado "simultáneo").</summary>
    public Action<AcademicoEnMemoria>? AntesDeGuardar { get; set; }

    /// <summary>Número de llamadas a <c>GuardarCambiosAsync</c>.</summary>
    public int Guardados { get; private set; }

    /// <summary>Último filtro de asignaturas recibido.</summary>
    public FiltroAsignaturas? UltimoFiltroAsignaturas { get; private set; }

    /// <summary>Último filtro de estudiantes recibido.</summary>
    public FiltroEstudiantes? UltimoFiltroEstudiantes { get; private set; }

    // ---------------------------------------------------------------- Siembra

    public DocenteDetalle AgregarDocente(int id, int usuarioId, string codigo, string nombre, string email, string? departamento = null)
    {
        var d = new DocenteDetalle(id, usuarioId, codigo, nombre, email, departamento);
        lock (Candado)
        {
            Docentes.Add(d);
        }

        return d;
    }

    public Asignatura AgregarAsignatura(string codigo, string nombre, string seccion, string periodo, int docenteId, bool activa = true)
    {
        var a = new Asignatura(codigo, nombre, seccion, periodo, docenteId);
        a.CambiarEstado(activa);
        lock (Candado)
        {
            IdProperty.SetValue(a, ++_siguienteAsignatura);
            Asignaturas[a.Id] = a;
        }

        return a;
    }

    public Estudiante AgregarEstudiante(string cuenta, string nombre, string email, bool activo = true, Usuario? usuario = null)
    {
        var e = usuario is null ? new Estudiante(cuenta, nombre, email) : new Estudiante(cuenta, nombre, email, usuario);
        lock (Candado)
        {
            IdProperty.SetValue(e, ++_siguienteEstudiante);
            if (usuario is not null)
            {
                Usuarios[usuario.Id] = usuario;
            }

            // El estado inicial no debe tocar al usuario (se fija aparte con su propio estado).
            if (!activo)
            {
                typeof(Estudiante).GetProperty(nameof(Estudiante.Activo))!.SetValue(e, false);
            }

            Estudiantes[e.Id] = e;
        }

        return e;
    }

    public Matricula AgregarMatricula(int asignaturaId, int estudianteId, EstadoMatricula estado = EstadoMatricula.Activa, DateTime? fecha = null)
    {
        var m = new Matricula(asignaturaId, estudianteId, fecha ?? new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc));
        m.CambiarEstado(estado);
        lock (Candado)
        {
            Matriculas[(asignaturaId, estudianteId)] = m;
        }

        return m;
    }

    /// <summary>Crea una unidad de trabajo nueva (una "petición").</summary>
    public UnidadAcademicaEnMemoria NuevaUnidad() => new(this);

    // ---------------------------------------------------------------- Utilidades internas

    internal void Registrar(string llamada)
    {
        lock (Candado)
        {
            Llamadas.Add(llamada);
        }
    }

    internal void RegistrarFiltro(FiltroAsignaturas f) => UltimoFiltroAsignaturas = f;

    internal void RegistrarFiltro(FiltroEstudiantes f) => UltimoFiltroEstudiantes = f;

    internal static T Clonar<T>(T original)
        where T : class
        => (T)Clonador.Invoke(original, null)!;

    internal static Estudiante ClonarEstudiante(Estudiante original)
    {
        var copia = Clonar(original);
        if (original.Usuario is { } usuario)
        {
            UsuarioDeEstudiante.SetValue(copia, Clonar(usuario));
        }

        return copia;
    }

    internal AsignaturaDetalle Detalle(Asignatura a)
    {
        var d = Docentes.Single(x => x.Id == a.DocenteId);
        return new AsignaturaDetalle(
            a.Id,
            a.Codigo,
            a.Nombre,
            a.Seccion,
            a.Periodo,
            a.Activa,
            new DocenteResumen(d.Id, d.NombreCompleto, d.CodigoEmpleado),
            Matriculas.Values.Count(m => m.AsignaturaId == a.Id && m.Estado == EstadoMatricula.Activa));
    }

    internal static EstudianteDetalle Detalle(Estudiante e)
        => new(e.Id, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, e.Activo, e.UsuarioId);

    internal MatriculaDetalle Detalle(Matricula m)
    {
        var e = Estudiantes[m.EstudianteId];
        return new MatriculaDetalle(m.AsignaturaId, m.EstudianteId, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, m.Estado.ToString(), m.FechaMatriculaUtc);
    }

    internal static Pagina<T> Paginar<T>(IReadOnlyList<T> ordenados, int pagina, int tamano)
    {
        var desplazamiento = (long)(pagina - 1) * tamano;
        var items = desplazamiento >= ordenados.Count ? [] : ordenados.Skip((int)desplazamiento).Take(tamano).ToList();
        return new Pagina<T>(items, ordenados.Count, pagina, tamano);
    }

    internal static bool Contiene(string texto, string? buscar)
        => buscar is null || texto.Contains(buscar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Aplica los cambios pendientes de una unidad con las restricciones de la base.</summary>
    internal ResultadoGuardado Confirmar(
        List<Asignatura> nuevasAsignaturas,
        List<Estudiante> nuevosEstudiantes,
        List<Matricula> nuevasMatriculas,
        List<Asignatura> asignaturasRastreadas,
        List<Estudiante> estudiantesRastreados,
        List<Matricula> matriculasRastreadas,
        List<int> asignaturasBorradas,
        List<int> estudiantesBorrados)
    {
        lock (Candado)
        {
            Guardados++;
            Llamadas.Add("GuardarCambios");
            AntesDeGuardar?.Invoke(this);
            if (GuardadosForzados.Count > 0)
            {
                return GuardadosForzados.Dequeue();
            }

            // Filas modificadas o borradas que ya no existen (DbUpdateConcurrencyException).
            if (asignaturasRastreadas.Any(a => !Asignaturas.ContainsKey(a.Id) && !asignaturasBorradas.Contains(a.Id))
                || estudiantesRastreados.Any(e => !Estudiantes.ContainsKey(e.Id) && !estudiantesBorrados.Contains(e.Id))
                || asignaturasBorradas.Any(id => !Asignaturas.ContainsKey(id))
                || estudiantesBorrados.Any(id => !Estudiantes.ContainsKey(id))
                || matriculasRastreadas.Any(m => !Matriculas.ContainsKey((m.AsignaturaId, m.EstudianteId))))
            {
                return ResultadoGuardado.RegistroInexistente;
            }

            // Estado resultante (para comprobar las restricciones).
            var asignaturas = new Dictionary<int, Asignatura>(Asignaturas);
            foreach (var a in asignaturasRastreadas)
            {
                asignaturas[a.Id] = a;
            }

            foreach (var id in asignaturasBorradas)
            {
                asignaturas.Remove(id);
            }

            var estudiantes = new Dictionary<int, Estudiante>(Estudiantes);
            foreach (var e in estudiantesRastreados)
            {
                estudiantes[e.Id] = e;
            }

            foreach (var id in estudiantesBorrados)
            {
                estudiantes.Remove(id);
            }

            var todasAsignaturas = asignaturas.Values.Concat(nuevasAsignaturas).ToList();
            var todosEstudiantes = estudiantes.Values.Concat(nuevosEstudiantes).ToList();

            // Índices únicos (la intercalación de SQL Server no distingue mayúsculas).
            var duplicado =
                todasAsignaturas.GroupBy(a => (a.Codigo.ToUpperInvariant(), a.Seccion.ToUpperInvariant(), a.Periodo.ToUpperInvariant())).Any(g => g.Count() > 1)
                || todosEstudiantes.GroupBy(e => e.NumeroCuenta.ToUpperInvariant()).Any(g => g.Count() > 1)
                || todosEstudiantes.GroupBy(e => e.EmailInstitucional.ToUpperInvariant()).Any(g => g.Count() > 1)
                || nuevasMatriculas.Any(m => Matriculas.ContainsKey((m.AsignaturaId, m.EstudianteId)))
                || nuevasMatriculas.GroupBy(m => (m.AsignaturaId, m.EstudianteId)).Any(g => g.Count() > 1);
            if (duplicado)
            {
                return ResultadoGuardado.Duplicado;
            }

            // Claves foráneas.
            var docentes = Docentes.Select(d => d.Id).ToHashSet();
            var matriculas = Matriculas.Values.Concat(nuevasMatriculas).ToList();
            var fkRota =
                todasAsignaturas.Any(a => !docentes.Contains(a.DocenteId))
                || nuevasMatriculas.Any(m => !asignaturas.ContainsKey(m.AsignaturaId) || !estudiantes.ContainsKey(m.EstudianteId))
                || asignaturasBorradas.Any(id => matriculas.Any(m => m.AsignaturaId == id) || AsignaturasConSesiones.Contains(id))
                || estudiantesBorrados.Any(id => matriculas.Any(m => m.EstudianteId == id) || EstudiantesConParticipaciones.Contains(id)
                    || EstudiantesConAsistencias.Contains(id) || EstudiantesConEventos.Contains(id));
            if (fkRota)
            {
                return ResultadoGuardado.ReferenciaInvalida;
            }

            // Confirmación.
            foreach (var a in asignaturasRastreadas)
            {
                Asignaturas[a.Id] = a;
            }

            foreach (var e in estudiantesRastreados)
            {
                Estudiantes[e.Id] = e;
                if (e.UsuarioId is { } usuarioId && e.Usuario is { } copia && Usuarios.TryGetValue(usuarioId, out var original))
                {
                    ActivoDeUsuario.SetValue(original, copia.Activo);
                    UsuarioDeEstudiante.SetValue(e, original);
                }
            }

            foreach (var m in matriculasRastreadas)
            {
                Matriculas[(m.AsignaturaId, m.EstudianteId)] = m;
            }

            foreach (var id in asignaturasBorradas)
            {
                Asignaturas.Remove(id);
            }

            foreach (var id in estudiantesBorrados)
            {
                Estudiantes.Remove(id);
            }

            foreach (var a in nuevasAsignaturas)
            {
                IdProperty.SetValue(a, ++_siguienteAsignatura);
                Asignaturas[a.Id] = a;
            }

            foreach (var e in nuevosEstudiantes)
            {
                IdProperty.SetValue(e, ++_siguienteEstudiante);
                Estudiantes[e.Id] = e;
            }

            foreach (var m in nuevasMatriculas)
            {
                Matriculas[(m.AsignaturaId, m.EstudianteId)] = m;
            }

            return ResultadoGuardado.Guardado;
        }
    }
}

/// <summary>
/// Repositorios y unidad de trabajo de UNA petición sobre <see cref="AcademicoEnMemoria"/> (equivale a un DbContext).
/// </summary>
public sealed class UnidadAcademicaEnMemoria(AcademicoEnMemoria almacen)
    : IAsignaturasRepository, IEstudiantesRepository, IMatriculasRepository, IConsultasDocentes, IUnidadDeTrabajo
{
    private readonly List<Asignatura> _nuevasAsignaturas = [];
    private readonly List<Estudiante> _nuevosEstudiantes = [];
    private readonly List<Matricula> _nuevasMatriculas = [];
    private readonly List<Asignatura> _asignaturas = [];
    private readonly List<Estudiante> _estudiantes = [];
    private readonly List<Matricula> _matriculas = [];
    private readonly List<int> _asignaturasBorradas = [];
    private readonly List<int> _estudiantesBorrados = [];

    public AcademicoEnMemoria Almacen => almacen;

    // ---------------------------------------------------------------- Asignaturas

    public Task<Pagina<AsignaturaDetalle>> ListarAsync(FiltroAsignaturas filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        almacen.Registrar($"Asignaturas.Listar({filtro})");
        lock (almacen.Candado)
        {
            almacen.RegistrarFiltro(filtro);
            var lista = almacen.Asignaturas.Values
                .Where(a => filtro.DocenteId is null || a.DocenteId == filtro.DocenteId)
                .Where(a => filtro.Periodo is null || string.Equals(a.Periodo, filtro.Periodo, StringComparison.OrdinalIgnoreCase))
                .Where(a => filtro.Activa is null || a.Activa == filtro.Activa)
                .Where(a => AcademicoEnMemoria.Contiene(a.Codigo, filtro.Buscar) || AcademicoEnMemoria.Contiene(a.Nombre, filtro.Buscar))
                .OrderBy(a => a.Codigo, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Seccion, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Periodo, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Id)
                .Select(almacen.Detalle)
                .ToList();
            return Task.FromResult(AcademicoEnMemoria.Paginar(lista, filtro.NumeroPagina, filtro.Tamano));
        }
    }

    Task<AsignaturaDetalle?> IAsignaturasRepository.ObtenerDetalleAsync(int id, CancellationToken cancellationToken)
    {
        almacen.Registrar($"Asignaturas.ObtenerDetalle({id})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Asignaturas.TryGetValue(id, out var a) ? almacen.Detalle(a) : null);
        }
    }

    public Task<EstadoAsignatura?> ObtenerEstadoAsync(int id, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Asignaturas.ObtenerEstado({id})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Asignaturas.TryGetValue(id, out var a) ? new EstadoAsignatura(a.Id, a.DocenteId, a.Activa) : null);
        }
    }

    Task<Asignatura?> IAsignaturasRepository.ObtenerAsync(int id, CancellationToken cancellationToken)
    {
        almacen.Registrar($"Asignaturas.Obtener({id})");
        lock (almacen.Candado)
        {
            if (!almacen.Asignaturas.TryGetValue(id, out var a))
            {
                return Task.FromResult<Asignatura?>(null);
            }

            var copia = AcademicoEnMemoria.Clonar(a);
            _asignaturas.Add(copia);
            return Task.FromResult<Asignatura?>(copia);
        }
    }

    public Task<bool> ExisteDuplicadoAsync(string codigo, string seccion, string periodo, int? excluirId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Asignaturas.ExisteDuplicado({codigo},{seccion},{periodo},{excluirId})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Asignaturas.Values.Any(a =>
                string.Equals(a.Codigo, codigo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Seccion, seccion, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Periodo, periodo, StringComparison.OrdinalIgnoreCase)
                && (excluirId is null || a.Id != excluirId)));
        }
    }

    public Task<bool> ExisteDocenteAsync(int docenteId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Asignaturas.ExisteDocente({docenteId})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Docentes.Any(d => d.Id == docenteId));
        }
    }

    Task<DependenciasAsignatura> IAsignaturasRepository.ObtenerDependenciasAsync(int id, CancellationToken cancellationToken)
    {
        almacen.Registrar($"Asignaturas.ObtenerDependencias({id})");
        lock (almacen.Candado)
        {
            return Task.FromResult(new DependenciasAsignatura(
                almacen.Matriculas.Values.Any(m => m.AsignaturaId == id),
                almacen.AsignaturasConSesiones.Contains(id),
                almacen.AsignaturasConVinculos.Contains(id)));
        }
    }

    public void Agregar(Asignatura asignatura)
    {
        almacen.Registrar("Asignaturas.Agregar");
        _nuevasAsignaturas.Add(asignatura);
    }

    public void Eliminar(Asignatura asignatura)
    {
        ArgumentNullException.ThrowIfNull(asignatura);
        almacen.Registrar($"Asignaturas.Eliminar({asignatura.Id})");
        _asignaturasBorradas.Add(asignatura.Id);
    }

    // ---------------------------------------------------------------- Estudiantes

    public Task<Pagina<EstudianteDetalle>> ListarAsync(FiltroEstudiantes filtro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        almacen.Registrar($"Estudiantes.Listar({filtro})");
        lock (almacen.Candado)
        {
            almacen.RegistrarFiltro(filtro);
            var lista = almacen.Estudiantes.Values
                .Where(e => filtro.Activo is null || e.Activo == filtro.Activo)
                .Where(e => AcademicoEnMemoria.Contiene(e.NumeroCuenta, filtro.Buscar)
                    || AcademicoEnMemoria.Contiene(e.NombreCompleto, filtro.Buscar)
                    || AcademicoEnMemoria.Contiene(e.EmailInstitucional, filtro.Buscar))
                .OrderBy(e => e.NumeroCuenta, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Id)
                .Select(AcademicoEnMemoria.Detalle)
                .ToList();
            return Task.FromResult(AcademicoEnMemoria.Paginar(lista, filtro.NumeroPagina, filtro.Tamano));
        }
    }

    Task<EstudianteDetalle?> IEstudiantesRepository.ObtenerDetalleAsync(int id, CancellationToken cancellationToken)
    {
        almacen.Registrar($"Estudiantes.ObtenerDetalle({id})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Estudiantes.TryGetValue(id, out var e) ? AcademicoEnMemoria.Detalle(e) : null);
        }
    }

    public Task<bool?> ObtenerActivoAsync(int id, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Estudiantes.ObtenerActivo({id})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Estudiantes.TryGetValue(id, out var e) ? (bool?)e.Activo : null);
        }
    }

    public Task<Estudiante?> ObtenerConUsuarioAsync(int id, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Estudiantes.ObtenerConUsuario({id})");
        lock (almacen.Candado)
        {
            if (!almacen.Estudiantes.TryGetValue(id, out var e))
            {
                return Task.FromResult<Estudiante?>(null);
            }

            var copia = AcademicoEnMemoria.ClonarEstudiante(e);
            _estudiantes.Add(copia);
            return Task.FromResult<Estudiante?>(copia);
        }
    }

    public Task<bool> ExisteNumeroCuentaAsync(string numeroCuenta, int? excluirId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Estudiantes.ExisteNumeroCuenta({numeroCuenta},{excluirId})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Estudiantes.Values.Any(e =>
                string.Equals(e.NumeroCuenta, numeroCuenta, StringComparison.OrdinalIgnoreCase) && (excluirId is null || e.Id != excluirId)));
        }
    }

    public Task<bool> ExisteEmailAsync(string emailInstitucional, int? excluirId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Estudiantes.ExisteEmail({emailInstitucional},{excluirId})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Estudiantes.Values.Any(e =>
                string.Equals(e.EmailInstitucional, emailInstitucional, StringComparison.OrdinalIgnoreCase) && (excluirId is null || e.Id != excluirId)));
        }
    }

    Task<DependenciasEstudiante> IEstudiantesRepository.ObtenerDependenciasAsync(int id, CancellationToken cancellationToken)
    {
        almacen.Registrar($"Estudiantes.ObtenerDependencias({id})");
        lock (almacen.Candado)
        {
            var usuario = almacen.Estudiantes.TryGetValue(id, out var e) && e.UsuarioId is not null;
            return Task.FromResult(new DependenciasEstudiante(
                almacen.Matriculas.Values.Any(m => m.EstudianteId == id),
                almacen.EstudiantesConParticipaciones.Contains(id),
                almacen.EstudiantesConAsistencias.Contains(id),
                almacen.EstudiantesConEventos.Contains(id),
                almacen.EstudiantesConVinculos.Contains(id),
                usuario));
        }
    }

    public void Agregar(Estudiante estudiante)
    {
        almacen.Registrar("Estudiantes.Agregar");
        _nuevosEstudiantes.Add(estudiante);
    }

    public void Eliminar(Estudiante estudiante)
    {
        ArgumentNullException.ThrowIfNull(estudiante);
        almacen.Registrar($"Estudiantes.Eliminar({estudiante.Id})");
        _estudiantesBorrados.Add(estudiante.Id);
    }

    // ---------------------------------------------------------------- Matrículas

    public Task<IReadOnlyList<MatriculaDetalle>> ListarPorAsignaturaAsync(int asignaturaId, EstadoMatricula? estado, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Matriculas.Listar({asignaturaId},{estado})");
        lock (almacen.Candado)
        {
            IReadOnlyList<MatriculaDetalle> lista = almacen.Matriculas.Values
                .Where(m => m.AsignaturaId == asignaturaId && (estado is null || m.Estado == estado))
                .Select(almacen.Detalle)
                .OrderBy(m => m.NumeroCuenta, StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.EstudianteId)
                .ToList();
            return Task.FromResult(lista);
        }
    }

    public Task<MatriculaDetalle?> ObtenerDetalleAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Matriculas.ObtenerDetalle({asignaturaId},{estudianteId})");
        lock (almacen.Candado)
        {
            return Task.FromResult(almacen.Matriculas.TryGetValue((asignaturaId, estudianteId), out var m) ? almacen.Detalle(m) : null);
        }
    }

    public Task<Matricula?> ObtenerAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default)
    {
        almacen.Registrar($"Matriculas.Obtener({asignaturaId},{estudianteId})");
        lock (almacen.Candado)
        {
            if (!almacen.Matriculas.TryGetValue((asignaturaId, estudianteId), out var m))
            {
                return Task.FromResult<Matricula?>(null);
            }

            var copia = AcademicoEnMemoria.Clonar(m);
            _matriculas.Add(copia);
            return Task.FromResult<Matricula?>(copia);
        }
    }

    public void Agregar(Matricula matricula)
    {
        ArgumentNullException.ThrowIfNull(matricula);
        almacen.Registrar($"Matriculas.Agregar({matricula.AsignaturaId},{matricula.EstudianteId})");
        _nuevasMatriculas.Add(matricula);
    }

    // ---------------------------------------------------------------- Docentes

    Task<IReadOnlyList<DocenteDetalle>> IConsultasDocentes.ListarAsync(CancellationToken cancellationToken)
    {
        almacen.Registrar("Docentes.Listar");
        lock (almacen.Candado)
        {
            IReadOnlyList<DocenteDetalle> lista = almacen.Docentes.OrderBy(d => d.NombreCompleto, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id).ToList();
            return Task.FromResult(lista);
        }
    }

    // ---------------------------------------------------------------- Unidad de trabajo

    public Task<ResultadoGuardado> GuardarCambiosAsync(CancellationToken cancellationToken = default)
    {
        var resultado = almacen.Confirmar(
            _nuevasAsignaturas,
            _nuevosEstudiantes,
            _nuevasMatriculas,
            _asignaturas,
            _estudiantes,
            _matriculas,
            _asignaturasBorradas,
            _estudiantesBorrados);

        // Como EF Core: tras guardar (o fallar y limpiar el rastreador), no queda nada pendiente.
        _nuevasAsignaturas.Clear();
        _nuevosEstudiantes.Clear();
        _nuevasMatriculas.Clear();
        _asignaturas.Clear();
        _estudiantes.Clear();
        _matriculas.Clear();
        _asignaturasBorradas.Clear();
        _estudiantesBorrados.Clear();
        return Task.FromResult(resultado);
    }
}
