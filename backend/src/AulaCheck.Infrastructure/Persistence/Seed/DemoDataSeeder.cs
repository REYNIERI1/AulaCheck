using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Persistence.Seed;

/// <summary>
/// Siembra idempotente de datos de DEMOSTRACIÓN (ficticios) en AulaCheckDB. Ver <c>database/seed/README.md</c>.
/// <list type="bullet">
/// <item>Todos los nombres empiezan con <c>[DEMO] </c> y los correos usan el dominio reservado <c>@demo.aulacheck.test</c>.</item>
/// <item>Los datos de Canvas y Zoom son SIMULADOS (<c>CanvasSimulator</c>, <c>ZoomSimulator</c>); no hay integración real.</item>
/// <item>La contraseña demo se guarda solo como hash (con sal distinta por usuario).</item>
/// <item>Datos académicos: si ya existe algún usuario del dominio demo (sin contar el administrador), no se vuelven a sembrar.</item>
/// <item>Administrador demo: etapa independiente; se crea solo si no existe su correo, aunque los demás datos ya existan.</item>
/// <item>Nunca modifica filas existentes.</item>
/// </list>
/// </summary>
public sealed class DemoDataSeeder
{
    /// <summary>Contraseña de TODOS los usuarios demo. Solo para desarrollo; en la base se guarda únicamente su hash.</summary>
    public const string DemoPassword = "Cambiar.Esta.Clave.Demo!1";

    private readonly string _contrasenaSembrada;

    /// <summary>Dominio reservado de los correos demo.</summary>
    public const string DominioDemo = "@demo.aulacheck.test";

    /// <summary>Prefijo de todos los nombres demo.</summary>
    public const string PrefijoDemo = "[DEMO] ";

    /// <summary>Correo del administrador demo (sin ficha de docente ni de estudiante).</summary>
    public const string EmailAdministrador = "admin" + DominioDemo;

    /// <summary>Nombre del administrador demo.</summary>
    public const string NombreAdministrador = PrefijoDemo + "Administrador";

    /// <summary>Proveedor simulado de cursos (no es Canvas real).</summary>
    public const string ProveedorCanvas = "CanvasSimulator";

    /// <summary>Proveedor simulado de reuniones (no es Zoom real).</summary>
    public const string ProveedorZoom = "ZoomSimulator";

    private const string Seccion = "DEMO";
    private const string Periodo = "2026-III";
    private const string IdReunionDemo = "SIM-ZOOM-DEMO-PM1-S01";

    private static readonly DateTime CreacionUtc = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime InicioSesionFinalizadaUtc = new(2026, 11, 9, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime InicioSesionProgramadaUtc = new(2026, 11, 23, 14, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan DuracionSesion = TimeSpan.FromMinutes(90);

    private static readonly (string Codigo, string Nombre, string Correo, string Departamento)[] DocentesDemo =
    [
        ("DEMO-D01", "[DEMO] Laura Méndez Ortiz", "docente01", "Ingeniería en Computación"),
        ("DEMO-D02", "[DEMO] Carlos Rivera Paz", "docente02", "Ingeniería en Computación"),
    ];

    // Los 8 primeros tienen usuario; los 2 últimos no (estudiantes importados sin cuenta).
    private static readonly (string Cuenta, string Nombre, string Correo, bool TieneUsuario)[] EstudiantesDemo =
    [
        ("DEMO-0001", "[DEMO] Ana Castillo Reyes", "estudiante01", true),
        ("DEMO-0002", "[DEMO] Bruno Díaz Flores", "estudiante02", true),
        ("DEMO-0003", "[DEMO] Carla Espinoza Mejía", "estudiante03", true),
        ("DEMO-0004", "[DEMO] Diego Fajardo López", "estudiante04", true),
        ("DEMO-0005", "[DEMO] Elena García Núñez", "estudiante05", true),
        ("DEMO-0006", "[DEMO] Fernando Hernández Cruz", "estudiante06", true),
        ("DEMO-0007", "[DEMO] Gabriela Ibarra Soto", "estudiante07", true),
        ("DEMO-0008", "[DEMO] Hugo Juárez Valle", "estudiante08", true),
        ("DEMO-0009", "[DEMO] Irene Lagos Pineda", "estudiante09", false),
        ("DEMO-0010", "[DEMO] Jorge Martínez Ruiz", "estudiante10", false),
    ];

    // Índice de docente (0..1) e índices de estudiantes matriculados (0..9).
    private static readonly (string Codigo, string Nombre, int Docente, int[] Estudiantes)[] AsignaturasDemo =
    [
        ("DEMO-PM1", "[DEMO] Programación Móvil I", 0, [0, 1, 2, 3, 4, 5, 6, 7, 8]),
        ("DEMO-BD1", "[DEMO] Bases de Datos I", 0, [0, 1, 2, 3, 4, 9]),
        ("DEMO-RED", "[DEMO] Redes de Computadoras", 1, [3, 4, 5, 6, 7, 8, 9]),
    ];

    // Intervalos de conexión en la sesión Finalizada (minutos desde el inicio, 0–90), por índice de estudiante.
    // Incluye reingresos: estudiante 1 con 3 intervalos; 2 y 7 con 2; 0 y 3 puntuales; 6 no se conecta.
    private static readonly (int Estudiante, (int Entrada, int Salida)[] Intervalos)[] ConexionesSesionFinalizada =
    [
        (0, [(1, 90)]),                       // puntual, toda la clase
        (1, [(3, 30), (35, 60), (65, 90)]),   // 3 intervalos (dos reingresos)
        (2, [(20, 50), (55, 90)]),            // llega tarde y reingresa una vez
        (3, [(0, 89)]),                       // puntual
        (4, [(25, 90)]),                      // tarde, un intervalo
        (5, [(5, 40)]),                       // se va temprano (bajo porcentaje)
        (7, [(2, 45), (50, 90)]),             // 2 intervalos
        (8, [(4, 90)]),                       // sin usuario, pero matriculado y conectado
        // índice 6 (DEMO-0007): no se conecta.
    ];

    private readonly IPasswordHasher _passwordHasher;

    /// <summary>Crea el sembrador. Si <paramref name="contrasena"/> es nula se usa <see cref="DemoPassword"/>.</summary>
    /// <exception cref="ArgumentException">Si la contraseña indicada tiene menos de 12 caracteres.</exception>
    public DemoDataSeeder(IPasswordHasher passwordHasher, string? contrasena = null)
    {
        ArgumentNullException.ThrowIfNull(passwordHasher);
        if (contrasena is not null && contrasena.Length < PersistenceServiceCollectionExtensions.SeedPasswordLongitudMinima)
        {
            throw new ArgumentException(
                $"La contraseña de siembra debe tener al menos {PersistenceServiceCollectionExtensions.SeedPasswordLongitudMinima} caracteres.",
                nameof(contrasena));
        }

        _passwordHasher = passwordHasher;
        _contrasenaSembrada = contrasena ?? DemoPassword;
    }

    /// <summary>Siembra los datos demo que aún no existen (versión síncrona, para <c>UseSeeding</c>).</summary>
    public void Seed(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        SembrarDatosAcademicos(context);
        SembrarAdministrador(context);
    }

    /// <summary>Siembra los datos demo que aún no existen (versión asíncrona, para <c>UseAsyncSeeding</c>).</summary>
    public async Task SeedAsync(DbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        await SembrarDatosAcademicosAsync(context, cancellationToken).ConfigureAwait(false);
        await SembrarAdministradorAsync(context, cancellationToken).ConfigureAwait(false);
    }

    // Datos académicos (usuarios docentes/estudiantes, perfiles, asignaturas, sesiones, eventos): todo o nada.
    private void SembrarDatosAcademicos(DbContext context)
    {
        if (YaSembrado(context))
        {
            return;
        }

        if (context.Database.CurrentTransaction is not null)
        {
            // Ya hay una transacción (p. ej. la de Migrate): se usa la misma.
            EjecutarEtapas(context);
            return;
        }

        var strategy = context.Database.CreateExecutionStrategy();
        strategy.Execute(() =>
        {
            context.ChangeTracker.Clear();
            using var transaction = context.Database.BeginTransaction();
            EjecutarEtapas(context);
            transaction.Commit();
        });
    }

    private async Task SembrarDatosAcademicosAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (await YaSembradoAsync(context, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (context.Database.CurrentTransaction is not null)
        {
            await EjecutarEtapasAsync(context, cancellationToken).ConfigureAwait(false);
            return;
        }

        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await EjecutarEtapasAsync(context, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    // El administrador demo no cuenta: así, si existiera antes que el resto, los datos académicos se siembran igual.
    private static bool YaSembrado(DbContext context)
        => context.Set<Usuario>().Any(u => u.Email.EndsWith(DominioDemo) && u.Email != EmailAdministrador);

    private static Task<bool> YaSembradoAsync(DbContext context, CancellationToken cancellationToken)
        => context.Set<Usuario>().AnyAsync(u => u.Email.EndsWith(DominioDemo) && u.Email != EmailAdministrador, cancellationToken);

    // Etapa independiente: administrador demo. Solo inserta si no existe su correo; nunca modifica filas existentes.
    // Es un único INSERT (atómico); si hay una transacción activa (la de Migrate), SaveChanges la usa.
    private void SembrarAdministrador(DbContext context)
    {
        if (context.Set<Usuario>().Any(u => u.Email == EmailAdministrador))
        {
            return;
        }

        context.Add(NuevoAdministrador());
        context.SaveChanges();
    }

    private async Task SembrarAdministradorAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (await context.Set<Usuario>().AnyAsync(u => u.Email == EmailAdministrador, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.Add(NuevoAdministrador());
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private Usuario NuevoAdministrador()
        => new(EmailAdministrador, _passwordHasher.Hash(_contrasenaSembrada), NombreAdministrador, RolUsuario.Administrador, CreacionUtc);

    // Se guarda por etapas porque cada una necesita los Ids (IDENTITY) generados por la anterior.
    private void EjecutarEtapas(DbContext context)
    {
        var datos = new DatosDemo();
        foreach (var etapa in Etapas(datos))
        {
            context.AddRange(etapa());
            context.SaveChanges();
        }
    }

    private async Task EjecutarEtapasAsync(DbContext context, CancellationToken cancellationToken)
    {
        var datos = new DatosDemo();
        foreach (var etapa in Etapas(datos))
        {
            context.AddRange(etapa());
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private IEnumerable<Func<IEnumerable<object>>> Etapas(DatosDemo d)
    {
        yield return () => CrearUsuarios(d);
        yield return () => CrearDocentesYEstudiantes(d);
        yield return () => CrearAsignaturas(d);
        yield return () => CrearMatriculasYSesiones(d);
        yield return () => CrearParticipacionesReunionYVinculos(d);
        yield return () => CrearEventos(d);
    }

    // Etapa 1: usuarios (docentes y 8 estudiantes). Hash con sal distinta por usuario.
    private IEnumerable<object> CrearUsuarios(DatosDemo d)
    {
        foreach (var doc in DocentesDemo)
        {
            d.UsuariosDocentes.Add(NuevoUsuario(doc.Correo, doc.Nombre, RolUsuario.Docente));
        }

        foreach (var est in EstudiantesDemo)
        {
            d.UsuariosEstudiantes.Add(est.TieneUsuario ? NuevoUsuario(est.Correo, est.Nombre, RolUsuario.Estudiante) : null);
        }

        return d.UsuariosDocentes.Concat(d.UsuariosEstudiantes.OfType<Usuario>());
    }

    private Usuario NuevoUsuario(string correo, string nombre, RolUsuario rol)
        => new(correo + DominioDemo, _passwordHasher.Hash(_contrasenaSembrada), nombre, rol, CreacionUtc);

    // Etapa 2: perfiles académicos. Se usan las sobrecargas que reciben el Usuario para que el dominio valide el rol.
    private static IEnumerable<object> CrearDocentesYEstudiantes(DatosDemo d)
    {
        for (var i = 0; i < DocentesDemo.Length; i++)
        {
            var doc = DocentesDemo[i];
            d.Docentes.Add(new Docente(d.UsuariosDocentes[i], doc.Codigo, doc.Departamento));
        }

        for (var i = 0; i < EstudiantesDemo.Length; i++)
        {
            var est = EstudiantesDemo[i];
            var usuario = d.UsuariosEstudiantes[i];
            d.Estudiantes.Add(usuario is null
                ? new Estudiante(est.Cuenta, est.Nombre, est.Correo + DominioDemo, usuarioId: null)
                : new Estudiante(est.Cuenta, est.Nombre, est.Correo + DominioDemo, usuario));
        }

        return d.Docentes.Cast<object>().Concat(d.Estudiantes);
    }

    // Etapa 3: asignaturas.
    private static IEnumerable<object> CrearAsignaturas(DatosDemo d)
    {
        foreach (var asig in AsignaturasDemo)
        {
            d.Asignaturas.Add(new Asignatura(asig.Codigo, asig.Nombre, Seccion, Periodo, d.Docentes[asig.Docente].Id));
        }

        return d.Asignaturas;
    }

    // Etapa 4: matrículas y sesiones (una Finalizada y una Programada en Programación Móvil I).
    private static IEnumerable<object> CrearMatriculasYSesiones(DatosDemo d)
    {
        var resultado = new List<object>();
        for (var a = 0; a < AsignaturasDemo.Length; a++)
        {
            foreach (var e in AsignaturasDemo[a].Estudiantes)
            {
                resultado.Add(new Matricula(d.Asignaturas[a].Id, d.Estudiantes[e].Id, CreacionUtc));
            }
        }

        var pm1 = d.Asignaturas[0].Id;
        d.SesionFinalizada = new SesionClase(
            pm1,
            "[DEMO] Sesión 1 – Introducción a Flutter",
            InicioSesionFinalizadaUtc,
            InicioSesionFinalizadaUtc + DuracionSesion);
        d.SesionFinalizada.Iniciar(InicioSesionFinalizadaUtc);
        d.SesionFinalizada.Finalizar(InicioSesionFinalizadaUtc + DuracionSesion);

        var sesionProgramada = new SesionClase(
            pm1,
            "[DEMO] Sesión 2 – Widgets y manejo de estado",
            InicioSesionProgramadaUtc,
            InicioSesionProgramadaUtc + DuracionSesion);

        resultado.Add(d.SesionFinalizada);
        resultado.Add(sesionProgramada);
        return resultado;
    }

    // Etapa 5: intervalos de conexión (con reingresos), reunión simulada y vínculos CanvasSimulator.
    private static IEnumerable<object> CrearParticipacionesReunionYVinculos(DatosDemo d)
    {
        var sesion = d.SesionFinalizada!;
        var resultado = new List<object>();

        foreach (var (est, intervalos) in ConexionesSesionFinalizada)
        {
            foreach (var (entrada, salida) in intervalos)
            {
                resultado.Add(new Participacion(
                    sesion.Id,
                    d.Estudiantes[est].Id,
                    sesion.InicioProgramadoUtc.AddMinutes(entrada),
                    sesion.InicioProgramadoUtc.AddMinutes(salida)));
            }
        }

        d.Reunion = new ReunionVirtual(sesion.Id, ProveedorZoom, IdReunionDemo, sesion.InicioProgramadoUtc.AddMinutes(-30));
        resultado.Add(d.Reunion);

        for (var a = 0; a < d.Asignaturas.Count; a++)
        {
            resultado.Add(new VinculoExterno(
                ProveedorCanvas, TipoEntidadExterna.Asignatura, d.Asignaturas[a].Id, $"SIM-CANVAS-COURSE-{1001 + a}"));
        }

        for (var e = 0; e < d.Estudiantes.Count; e++)
        {
            resultado.Add(new VinculoExterno(
                ProveedorCanvas, TipoEntidadExterna.Estudiante, d.Estudiantes[e].Id, $"SIM-CANVAS-USER-{2001 + e}"));
        }

        return resultado;
    }

    // Etapa 6: eventos crudos ZoomSimulator (Ingreso/Salida por intervalo) + un participante NO identificado.
    private static IEnumerable<object> CrearEventos(DatosDemo d)
    {
        var reunion = d.Reunion!;
        var inicio = d.SesionFinalizada!.InicioProgramadoUtc;
        var procesadoEn = d.SesionFinalizada.FinRealUtc!.Value.AddMinutes(1);
        var resultado = new List<object>();

        foreach (var (est, intervalos) in ConexionesSesionFinalizada)
        {
            var estudiante = d.Estudiantes[est];
            var idParticipante = $"SIM-P-{est + 1:0000}";
            foreach (var (entrada, salida) in intervalos)
            {
                foreach (var (tipo, minuto) in new[] { (TipoEventoParticipante.Ingreso, entrada), (TipoEventoParticipante.Salida, salida) })
                {
                    var evento = NuevoEvento(reunion, idParticipante, estudiante.NombreCompleto, estudiante.EmailInstitucional, tipo, inicio.AddMinutes(minuto));
                    evento.IdentificarEstudiante(estudiante.Id);
                    evento.MarcarProcesado(procesadoEn);
                    resultado.Add(evento);
                }
            }
        }

        // Participante que el simulador reporta pero que no corresponde a ningún estudiante (EstudianteId NULL, pendiente).
        const string invitado = "SIM-P-9001";
        resultado.Add(NuevoEvento(reunion, invitado, "[DEMO] Invitado sin identificar", null, TipoEventoParticipante.Ingreso, inicio.AddMinutes(10)));
        resultado.Add(NuevoEvento(reunion, invitado, "[DEMO] Invitado sin identificar", null, TipoEventoParticipante.Salida, inicio.AddMinutes(30)));

        return resultado;
    }

    private static EventoParticipante NuevoEvento(
        ReunionVirtual reunion, string idParticipante, string nombre, string? email, TipoEventoParticipante tipo, DateTime ocurridoUtc)
    {
        // Clave determinista: proveedor + reunión + participante + tipo + instante.
        var clave = $"{reunion.Proveedor}:{reunion.IdReunionExterna}:{idParticipante}:{tipo}:{ocurridoUtc:yyyyMMdd'T'HHmmss'Z'}";
        return new EventoParticipante(reunion.Id, idParticipante, nombre, email, tipo, ocurridoUtc, ocurridoUtc.AddSeconds(2), clave);
    }

    /// <summary>Entidades creadas en etapas anteriores (sus Ids ya están asignados tras cada SaveChanges).</summary>
    private sealed class DatosDemo
    {
        public List<Usuario> UsuariosDocentes { get; } = [];

        public List<Usuario?> UsuariosEstudiantes { get; } = [];

        public List<Docente> Docentes { get; } = [];

        public List<Estudiante> Estudiantes { get; } = [];

        public List<Asignatura> Asignaturas { get; } = [];

        public SesionClase? SesionFinalizada { get; set; }

        public ReunionVirtual? Reunion { get; set; }
    }
}
