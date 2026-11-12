using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.IntegrationTests.Soporte;
using AulaCheck.Pruebas.Compartido;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 5: API contra la AulaCheckDB REAL con una ruta de datos del simulador de Canvas configurable (periodo por
/// defecto, un escenario o una instantánea temporal de QA en <c>.tools</c>) y, opcionalmente, interceptores de EF Core.
/// </summary>
public sealed class CanvasE2EFactory(string? rutaDatos = null, params IInterceptor[] interceptores) : ApiFactoryBase
{
    protected override Dictionary<string, string?> Configuracion()
    {
        var config = base.Configuracion();
        config["ConnectionStrings:AulaCheckDb"] = AulaCheckDbE2EFixture.CadenaConexion;
        config["Database:SeedDemoData"] = "false";
        if (rutaDatos is not null)
        {
            config["Integrations:Canvas:RutaDatos"] = rutaDatos;
        }

        return config;
    }

    protected override void ConfigurarServicios(IServiceCollection services)
    {
        if (interceptores.Length > 0)
        {
            services.ConfigureDbContext<AulaCheckDbContext>(o => o.AddInterceptors(interceptores));
        }
    }
}

/// <summary>Momento en que se provoca un fallo a mitad de la aplicación.</summary>
public enum MomentoFallo
{
    /// <summary>Guardado 1 del aplicador: los cambios académicos.</summary>
    Academico,

    /// <summary>Guardado 2 del aplicador: los vínculos nuevos.</summary>
    Vinculos,

    /// <summary>UPDATE condicional del cierre Exitosa (ExecuteUpdate, dentro de la transacción).</summary>
    CierreExitosa,
}

/// <summary>Lanza una excepción en el guardado académico o en el de vínculos (SaveChanges).</summary>
public sealed class FalloEnGuardado(MomentoFallo momento) : SaveChangesInterceptor
{
    public int Disparos;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var entradas = eventData.Context!.ChangeTracker.Entries().ToList();
        var disparar = momento switch
        {
            MomentoFallo.Academico => entradas.Any(e => e.State == EntityState.Added && e.Entity is Asignatura),
            MomentoFallo.Vinculos => entradas.Any(e => e.State == EntityState.Added && e.Entity is VinculoExterno),
            _ => false,
        };
        if (disparar)
        {
            Interlocked.Increment(ref Disparos);
            throw new InvalidOperationException("Fallo programado por QA (secreto@qa.aulacheck.test QAC-0001).");
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>Utilidades para reconocer el UPDATE condicional del cierre Exitosa de la bitácora.</summary>
internal static class ComandosBitacora
{
    public static bool EsCierreExitosa(DbCommand command)
        => command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains("Sincronizaciones", StringComparison.OrdinalIgnoreCase)
            && (command.CommandText.Contains("N'Exitosa'", StringComparison.Ordinal)
                || command.Parameters.Cast<DbParameter>().Any(p => Equals(p.Value, "Exitosa")));
}

/// <summary>Lanza una excepción justo antes del UPDATE del cierre Exitosa (después de aplicar los cambios).</summary>
public sealed class FalloEnCierreExitosa : DbCommandInterceptor
{
    public int Disparos;

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (ComandosBitacora.EsCierreExitosa(command))
        {
            Interlocked.Increment(ref Disparos);
            throw new InvalidOperationException("Fallo programado por QA en el cierre Exitosa.");
        }

        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>
/// Simula OTRA petición que cierra la bitácora (como Fallida) justo antes del cierre Exitosa: lo hace por otra conexión
/// con el mismo UPDATE condicional. El cierre Exitosa de la sincronización debe devolver false y revertirlo todo.
/// </summary>
public sealed class CierreDeOtraPeticion : DbCommandInterceptor
{
    public const string Marca = "QA-CIERRE-DE-OTRA-PETICION";
    public int Disparos;

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Disparos == 0 && ComandosBitacora.EsCierreExitosa(command))
        {
            Interlocked.Increment(ref Disparos);
            var n = await CanvasE2E.EjecutarAsync(
                """
                UPDATE integracion.Sincronizaciones SET Resultado = N'Fallida', FinUtc = InicioUtc, Detalle = @d
                WHERE Tipo = N'Academica' AND Resultado = N'EnCurso';
                """,
                ("@d", "{\"periodo\":\"2026-III\",\"errores\":[{\"codigo\":\"" + Marca + "\"}],\"advertencias\":[]}"));
            Assert.Equal(1, n);
        }

        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>Tipo de violación 547 que provoca <see cref="Violacion547"/>.</summary>
public enum TipoViolacion
{
    /// <summary>Clave foránea (matrícula a una asignatura inexistente).</summary>
    ClaveForanea,

    /// <summary>CHECK (estado de matrícula no válido).</summary>
    Check,
}

/// <summary>Antes del guardado académico, altera una matrícula nueva para que la base la rechace con un error 547.</summary>
public sealed class Violacion547(TipoViolacion tipo) : SaveChangesInterceptor
{
    public int Disparos;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (Disparos == 0)
        {
            var nuevas = eventData.Context!.ChangeTracker.Entries<Matricula>().Where(e => e.State == EntityState.Added).ToList();
            var objetivo = tipo == TipoViolacion.ClaveForanea
                ? nuevas.FirstOrDefault(e => e.Reference(m => m.Asignatura).CurrentValue is null) // asignatura existente (sin navegación)
                : nuevas.FirstOrDefault();
            if (objetivo is not null)
            {
                Interlocked.Increment(ref Disparos);
                if (tipo == TipoViolacion.ClaveForanea)
                {
                    objetivo.Property(m => m.AsignaturaId).CurrentValue = 2_000_000_000;
                }
                else
                {
                    objetivo.Property(m => m.Estado).CurrentValue = (EstadoMatricula)99;
                }
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>
/// Edición manual simultánea: justo antes del guardado académico, otra conexión confirma un estudiante con el número
/// de cuenta <see cref="InstantaneaQa.CuentaQa1"/> (que la sincronización está a punto de crear).
/// </summary>
public sealed class InsercionConcurrente : SaveChangesInterceptor
{
    public int Disparos;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (Disparos == 0 && eventData.Context!.ChangeTracker.Entries<Estudiante>().Any(e => e.State == EntityState.Added && e.Entity.NumeroCuenta == InstantaneaQa.CuentaQa1))
        {
            Interlocked.Increment(ref Disparos);
            await CanvasE2E.EjecutarAsync(
                "INSERT INTO academico.Estudiantes (NumeroCuenta, NombreCompleto, EmailInstitucional, Activo) VALUES (@c, N'[QA] Edicion manual simultanea', N'qa-simultanea@qa.aulacheck.test', 1);",
                ("@c", InstantaneaQa.CuentaQa1));
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>
/// Instantánea EXTENDIDA de QA (ficticia), escrita en <c>.tools/qa-canvas-&lt;guid&gt;</c>: el periodo por defecto más
/// 2 cursos, 2 estudiantes y 3 inscripciones propios de la prueba. Así la prueba crea filas propias tanto sobre la
/// base recién sembrada como después de la sincronización real (que ya contiene todo el periodo por defecto).
/// <list type="bullet">
/// <item>Curso QA1 (<c>QAC-CANVAS1</c>, docente02) con el estudiante QA1 activo.</item>
/// <item>Curso QA2 (<c>QAC-CANVAS2</c>, docente01) solo con el estudiante QA2 inactivo: queda sin matrículas.</item>
/// <item>Estudiante QA1 (<c>QAC-0001</c>) también activo en PM1 (curso existente).</item>
/// <item>Estudiante QA2 (<c>QAC-0002</c>) solo con la inscripción inactiva: queda sin matrículas.</item>
/// </list>
/// Los códigos <c>QAC-</c> NO coinciden con los filtros de la limpieza [QA] de la Fase 4 (que no borra vínculos).
/// </summary>
public static class InstantaneaQa
{
    public const string CursoQa1 = "SIM-CANVAS-COURSE-QA9001";
    public const string CursoQa2 = "SIM-CANVAS-COURSE-QA9002";
    public const string UsuarioQa1 = "SIM-CANVAS-USER-QA9001";
    public const string UsuarioQa2 = "SIM-CANVAS-USER-QA9002";
    public const string CodigoQa1 = "QAC-CANVAS1";
    public const string CodigoQa2 = "QAC-CANVAS2";
    public const string CuentaQa1 = "QAC-0001";
    public const string CuentaQa2 = "QAC-0002";

    /// <summary>Crea la carpeta (raíz para <c>Integrations:Canvas:RutaDatos</c>). Borrarla con <see cref="CarpetaTemporalQa.Borrar"/>.</summary>
    public static string Crear()
    {
        var origen = Path.Combine(CarpetaTemporalQa.RaizRepositorio(), "simulators", "data", "canvas", "2026-III");
        var raiz = CarpetaTemporalQa.Crear();
        var carpeta = Path.Combine(raiz, "2026-III");
        Directory.CreateDirectory(carpeta);

        var cursos = JsonNode.Parse(File.ReadAllText(Path.Combine(origen, "courses.json")))!.AsArray();
        cursos.Add(Curso(CursoQa1, CodigoQa1, "[QA] Curso Canvas 1", "docente02@demo.aulacheck.test"));
        cursos.Add(Curso(CursoQa2, CodigoQa2, "[QA] Curso Canvas 2", "docente01@demo.aulacheck.test"));

        var usuarios = JsonNode.Parse(File.ReadAllText(Path.Combine(origen, "users.json")))!.AsArray();
        usuarios.Add(Usuario(UsuarioQa1, CuentaQa1, "[QA] Estudiante Canvas 1", "qac-0001@qa.aulacheck.test"));
        usuarios.Add(Usuario(UsuarioQa2, CuentaQa2, "[QA] Estudiante Canvas 2", "qac-0002@qa.aulacheck.test"));

        var inscripciones = JsonNode.Parse(File.ReadAllText(Path.Combine(origen, "enrollments.json")))!.AsArray();
        inscripciones.Add(Inscripcion("SIM-CANVAS-ENR-QA9001", CursoQa1, UsuarioQa1, "active"));
        inscripciones.Add(Inscripcion("SIM-CANVAS-ENR-QA9002", "SIM-CANVAS-COURSE-1001", UsuarioQa1, "active"));
        inscripciones.Add(Inscripcion("SIM-CANVAS-ENR-QA9003", CursoQa2, UsuarioQa2, "inactive"));

        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(origen, "manifest.json")))!;
        manifest["totales"]!["cursos"] = cursos.Count;
        manifest["totales"]!["estudiantes"] = usuarios.Count;
        manifest["totales"]!["inscripciones"] = inscripciones.Count;
        File.WriteAllText(Path.Combine(carpeta, "manifest.json"), manifest.ToJsonString());
        File.WriteAllText(Path.Combine(carpeta, "courses.json"), cursos.ToJsonString());
        File.WriteAllText(Path.Combine(carpeta, "users.json"), usuarios.ToJsonString());
        File.WriteAllText(Path.Combine(carpeta, "enrollments.json"), inscripciones.ToJsonString());
        return raiz;
    }

    private static JsonObject Curso(string id, string codigo, string nombre, string docente) => new()
    {
        ["id"] = id, ["course_code"] = codigo, ["name"] = nombre, ["section"] = "QA", ["term"] = "2026-III", ["teacher_email"] = docente,
    };

    private static JsonObject Usuario(string id, string cuenta, string nombre, string email) => new()
    {
        ["id"] = id, ["sis_user_id"] = cuenta, ["name"] = nombre, ["login_id"] = email, ["email"] = email,
    };

    private static JsonObject Inscripcion(string id, string curso, string usuario, string estado) => new()
    {
        ["id"] = id, ["course_id"] = curso, ["user_id"] = usuario, ["type"] = "StudentEnrollment", ["enrollment_state"] = estado,
    };
}

/// <summary>
/// Línea base DINÁMICA de una E2E: Id máximos y filas de la bitácora al empezar, estado de las matrículas existentes y
/// huella. La limpieza solo borra lo que tenga un Id mayor (lo que creó la prueba) y restaura el estado de las
/// matrículas existentes; nunca toca los datos de una sincronización real anterior.
/// </summary>
/// <remarks><c>Sincronizado</c>: la base ya contiene el periodo por defecto sincronizado (vínculo de DEMO-IS1).</remarks>
public sealed record LineaBase(
    int MaxAsignaturas, int MaxEstudiantes, int MaxMatriculas, int MaxVinculos, int MaxSincronizaciones, int FilasBitacora,
    bool Sincronizado, IReadOnlyList<string> EstadosMatriculas, IReadOnlyList<string> Huella);

/// <summary>Utilidades de las E2E de la Fase 5.</summary>
public static class CanvasE2E
{
    public const string Ruta = "/api/integraciones/canvas/sincronizaciones";

    /// <summary>Máximo de filas que una prueba puede crear por tabla (protección de la limpieza).</summary>
    public const int MaximoFilasPorTabla = 300;

    public static string Escenario(string nombre) => "simulators/data/canvas/escenarios/" + nombre;

    /// <summary>
    /// Toma la línea base. Solo admite los dos estados conocidos: recién sembrado (13 vínculos, ninguno de matrícula) o
    /// con el periodo 2026-III ya sincronizado (DEMO-IS1, 5 estudiantes y 11 matrículas vinculados). En cualquier otro
    /// estado, o si hay una sincronización EnCurso (la prueba la marcaría como interrumpida), falla SIN escribir nada.
    /// </summary>
    public static async Task<LineaBase> TomarLineaBaseAsync()
    {
        var f = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("""
            SELECT DB_NAME() AS db,
                   (SELECT ISNULL(MAX(Id), 0) FROM academico.Asignaturas) AS a,
                   (SELECT ISNULL(MAX(Id), 0) FROM academico.Estudiantes) AS e,
                   (SELECT ISNULL(MAX(Id), 0) FROM academico.Matriculas) AS m,
                   (SELECT ISNULL(MAX(Id), 0) FROM integracion.VinculosExternos) AS v,
                   (SELECT ISNULL(MAX(Id), 0) FROM integracion.Sincronizaciones) AS s,
                   (SELECT COUNT(*) FROM integracion.Sincronizaciones) AS filasS,
                   (SELECT COUNT(*) FROM integracion.Sincronizaciones WHERE Resultado = N'EnCurso') AS enCurso,
                   (SELECT COUNT(*) FROM integracion.VinculosExternos) AS vinculos,
                   (SELECT COUNT(*) FROM integracion.VinculosExternos WHERE Proveedor = N'CanvasSimulator' AND TipoEntidad = N'Matricula') AS vincMat,
                   (SELECT COUNT(*) FROM integracion.VinculosExternos v JOIN academico.Asignaturas a ON a.Id = v.EntidadId
                      WHERE v.TipoEntidad = N'Asignatura' AND v.IdExterno = N'SIM-CANVAS-COURSE-1004' AND a.Codigo = N'DEMO-IS1') AS is1,
                   (SELECT COUNT(*) FROM integracion.VinculosExternos v JOIN academico.Estudiantes e ON e.Id = v.EntidadId
                      WHERE v.TipoEntidad = N'Estudiante' AND v.IdExterno LIKE N'SIM-CANVAS-USER-300[1-5]' AND e.NumeroCuenta LIKE N'DEMO-100[1-5]') AS nuevos,
                   (SELECT COUNT(*) FROM integracion.VinculosExternos WHERE IdExterno LIKE N'%QA9%' OR IdExterno LIKE N'%QA-%') AS restosQa
            """));
        Assert.Equal("AulaCheckDB", f["db"]);
        int I(string k) => Convert.ToInt32(f[k], CultureInfo.InvariantCulture);
        var descripcion = $"asig {I("a")}, est {I("e")}, mat {I("m")}, vínculos {I("vinculos")} (matrícula {I("vincMat")}), bitácoras {I("filasS")} (EnCurso {I("enCurso")}), IS1 {I("is1")}, nuevos {I("nuevos")}, restos QA {I("restosQa")}";
        Assert.True(I("enCurso") == 0 && I("restosQa") == 0, "Estado no admitido (hay una sincronización EnCurso o restos de QA); la prueba no escribe nada: " + descripcion);
        var puro = I("vinculos") == 13 && I("vincMat") == 0 && I("is1") == 0;
        var sincronizado = I("is1") == 1 && I("nuevos") == 5 && I("vincMat") >= 11;
        Assert.True(puro || sincronizado, "Estado de AulaCheckDB no reconocido (ni recién sembrado ni con 2026-III sincronizado); la prueba no escribe nada: " + descripcion);

        return new LineaBase(I("a"), I("e"), I("m"), I("v"), I("s"), I("filasS"), sincronizado, await EstadosMatriculasAsync(I("m")), await HuellaAsync());
    }

    /// <summary>Huella de huella-datos.sql (filas y checksum por tabla), incluida TokensRevocados.</summary>
    public static async Task<List<string>> HuellaAsync(bool incluirBitacora = true)
    {
        var filas = await AulaCheckDbE2EFixture.ConsultarAsync("""
            SELECT 'seguridad.Usuarios' AS tabla, COUNT(*) AS filas,
                   CHECKSUM_AGG(CHECKSUM(Id, Email, PasswordHash, NombreCompleto, Rol, Activo, CreadoEnUtc)) AS huella
            FROM seguridad.Usuarios WHERE Id IN (SELECT Id FROM seguridad.Usuarios WHERE Email NOT LIKE N'admin%')
            UNION ALL SELECT 'academico.Docentes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Docentes
            UNION ALL SELECT 'academico.Estudiantes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Estudiantes
            UNION ALL SELECT 'academico.Asignaturas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asignaturas
            UNION ALL SELECT 'academico.Matriculas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Matriculas
            UNION ALL SELECT 'academico.SesionesClase', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.SesionesClase
            UNION ALL SELECT 'academico.Participaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Participaciones
            UNION ALL SELECT 'academico.Asistencias', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asistencias
            UNION ALL SELECT 'academico.AjustesAsistencia', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AjustesAsistencia
            UNION ALL SELECT 'integracion.VinculosExternos', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.VinculosExternos
            UNION ALL SELECT 'integracion.ReunionesVirtuales', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.ReunionesVirtuales
            UNION ALL SELECT 'integracion.EventosParticipante', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.EventosParticipante
            UNION ALL SELECT 'integracion.Sincronizaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.Sincronizaciones
            UNION ALL SELECT 'seguridad.TokensRevocados', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM seguridad.TokensRevocados
            ORDER BY tabla
            """);
        return filas.Where(f => incluirBitacora || !Equals(f["tabla"], "integracion.Sincronizaciones"))
            .Select(f => $"{f["tabla"]}|{f["filas"]}|{f["huella"]}").ToList();
    }

    /// <summary>Huella sin la bitácora: tablas académicas y VinculosExternos ("solo cambia la bitácora").</summary>
    public static Task<List<string>> HuellaSinBitacoraAsync() => HuellaAsync(incluirBitacora: false);

    public static async Task<int> ContarAsync(string sql, params (string, object)[] p)
        => Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(sql, p))["n"], CultureInfo.InvariantCulture);

    /// <summary>Filas creadas por encima de la línea base: "asig|est|mat|vínculos|bitácoras".</summary>
    public static async Task<string> NuevasAsync(LineaBase b)
    {
        ArgumentNullException.ThrowIfNull(b);
        var f = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            """
            SELECT (SELECT COUNT(*) FROM academico.Asignaturas WHERE Id > @a) AS a, (SELECT COUNT(*) FROM academico.Estudiantes WHERE Id > @e) AS e,
                   (SELECT COUNT(*) FROM academico.Matriculas WHERE Id > @m) AS m, (SELECT COUNT(*) FROM integracion.VinculosExternos WHERE Id > @v) AS v,
                   (SELECT COUNT(*) FROM integracion.Sincronizaciones WHERE Id > @s) AS s
            """,
            ("@a", b.MaxAsignaturas), ("@e", b.MaxEstudiantes), ("@m", b.MaxMatriculas), ("@v", b.MaxVinculos), ("@s", b.MaxSincronizaciones)));
        return $"{f["a"]}|{f["e"]}|{f["m"]}|{f["v"]}|{f["s"]}";
    }

    /// <summary>Ejecuta una sentencia de escritura de la prueba, solo sobre AulaCheckDB.</summary>
    public static async Task<int> EjecutarAsync(string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(AulaCheckDbE2EFixture.CadenaConexion);
        await connection.OpenAsync();
        if (!string.Equals(connection.Database, "AulaCheckDB", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Las E2E de la Fase 5 solo escriben en AulaCheckDB.");
        }

#pragma warning disable CA2100 // Sentencias constantes de las pruebas; los valores van como parámetros.
        await using var command = new SqlCommand("IF DB_NAME() <> N'AulaCheckDB' THROW 50000, N'Destino distinto de AulaCheckDB', 1;\n" + sql, connection);
#pragma warning restore CA2100
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
        {
            command.Parameters.AddWithValue(nombre, valor);
        }

        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> EstadosMatriculasAsync(int maxId)
        => (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id, Estado FROM academico.Matriculas WHERE Id <= @m ORDER BY Id", ("@m", maxId)))
            .Select(f => $"{f["Id"]}|{f["Estado"]}").ToList();

    /// <summary>
    /// Borra lo que creó la prueba (Id mayor que la línea base), en una sola transacción y en el orden obligatorio
    /// (vínculos Matricula → matrículas → otros vínculos → estudiantes y asignaturas → bitácora), y restaura el estado
    /// de las matrículas existentes. Si una tabla tiene más filas nuevas que <see cref="MaximoFilasPorTabla"/>, aborta
    /// sin borrar nada. Reintenta hasta 4 veces ante tiempos agotados (es una sola transacción).
    /// </summary>
    public static async Task LimpiarAsync(LineaBase b)
    {
        ArgumentNullException.ThrowIfNull(b);
        for (var intento = 1; ; intento++)
        {
            try
            {
                await LimpiarUnaVezAsync(b);
                return;
            }
            catch (SqlException ex) when (intento < 4 && ex.Number != 50001)
            {
                await Task.Delay(TimeSpan.FromSeconds(15));
            }
        }
    }

    private static async Task LimpiarUnaVezAsync(LineaBase b)
    {
        await EjecutarAsync(
            $"""
            SET XACT_ABORT ON;
            SET QUOTED_IDENTIFIER ON;
            BEGIN TRAN;
            IF (SELECT COUNT(*) FROM academico.Asignaturas WHERE Id > @a) > {MaximoFilasPorTabla}
               OR (SELECT COUNT(*) FROM academico.Estudiantes WHERE Id > @e) > {MaximoFilasPorTabla}
               OR (SELECT COUNT(*) FROM academico.Matriculas WHERE Id > @m) > {MaximoFilasPorTabla}
               OR (SELECT COUNT(*) FROM integracion.VinculosExternos WHERE Id > @v) > {MaximoFilasPorTabla}
               OR (SELECT COUNT(*) FROM integracion.Sincronizaciones WHERE Id > @s) > {MaximoFilasPorTabla}
                THROW 50001, N'Demasiadas filas nuevas: la limpieza de QA no borra nada.', 1;
            -- 1. Vínculos Matricula nuevos.
            DELETE FROM integracion.VinculosExternos WHERE Id > @v AND TipoEntidad = N'Matricula';
            -- 2. Matrículas creadas.
            DELETE FROM academico.Matriculas WHERE Id > @m;
            -- 3. Vínculos nuevos de estudiantes y asignaturas.
            DELETE FROM integracion.VinculosExternos WHERE Id > @v;
            -- 4. Estudiantes y asignaturas nuevos.
            DELETE FROM academico.Estudiantes WHERE Id > @e;
            DELETE FROM academico.Asignaturas WHERE Id > @a;
            -- 5. Bitácoras creadas por la prueba.
            DELETE FROM integracion.Sincronizaciones WHERE Id > @s;
            COMMIT;
            """,
            ("@a", b.MaxAsignaturas), ("@e", b.MaxEstudiantes), ("@m", b.MaxMatriculas), ("@v", b.MaxVinculos), ("@s", b.MaxSincronizaciones));

        foreach (var fila in b.EstadosMatriculas)
        {
            var partes = fila.Split('|');
            await EjecutarAsync(
                "UPDATE academico.Matriculas SET Estado = @estado WHERE Id = @id AND Id <= @m AND Estado <> @estado",
                ("@estado", partes[1]),
                ("@id", int.Parse(partes[0], CultureInfo.InvariantCulture)),
                ("@m", b.MaxMatriculas));
        }
    }

    /// <summary>Tras la limpieza: huella idéntica a la de la línea base y nada por encima de sus Id.</summary>
    public static async Task VerificarIntegridadAsync(LineaBase b)
    {
        ArgumentNullException.ThrowIfNull(b);
        Assert.Equal("0|0|0|0|0", await NuevasAsync(b));
        Assert.Equal(b.FilasBitacora, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.Sincronizaciones"));
        Assert.Equal(b.EstadosMatriculas, await EstadosMatriculasAsync(b.MaxMatriculas));
        Assert.Equal(b.Huella, await HuellaAsync());
    }

    public static async Task<(HttpStatusCode Codigo, JsonElement Json, string Texto)> PostAsync(HttpClient client, string token, string periodo = "2026-III")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Ruta)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { periodo }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var r = await client.SendAsync(request);
        var texto = await r.Content.ReadAsStringAsync();
        var json = Parse(texto);
        if (r.StatusCode == HttpStatusCode.Created)
        {
            Assert.Equal($"{Ruta}/{json.GetProperty("id").GetInt32()}", r.Headers.Location!.AbsolutePath);
        }

        return (r.StatusCode, json, texto);
    }

    public static async Task<(HttpStatusCode Codigo, JsonElement Json)> GetAsync(HttpClient client, string token, string ruta)
    {
        using var r = await Http.GetAsync(client, ruta, token);
        return (r.StatusCode, Parse(await r.Content.ReadAsStringAsync()));
    }

    private static JsonElement Parse(string texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return default;
        }

        using var doc = JsonDocument.Parse(texto);
        return doc.RootElement.Clone();
    }

    /// <summary>"c|v|s|o" o "c|r|t|s|o" de un bloque del resumen.</summary>
    public static string Contadores(JsonElement s, string bloque)
    {
        var e = s.GetProperty("resumen").GetProperty(bloque);
        return e.TryGetProperty("creadas", out var creadas)
            ? $"{creadas.GetInt32()}|{e.GetProperty("reactivadas").GetInt32()}|{e.GetProperty("retiradas").GetInt32()}|{e.GetProperty("sinCambios").GetInt32()}|{e.GetProperty("omitidas").GetInt32()}"
            : $"{e.GetProperty("creados").GetInt32()}|{e.GetProperty("vinculados").GetInt32()}|{e.GetProperty("sinCambios").GetInt32()}|{e.GetProperty("omitidos").GetInt32()}";
    }

    public static string Resumen(JsonElement s) => $"{Contadores(s, "cursos")} / {Contadores(s, "estudiantes")} / {Contadores(s, "matriculas")}";

    /// <summary>Filas que debe haber creado UNA sincronización exitosa, según su resumen: "asig|est|mat|vínculos".</summary>
    public static string FilasSegunResumen(JsonElement s)
    {
        int N(string bloque, string campo) => s.GetProperty("resumen").GetProperty(bloque).GetProperty(campo).GetInt32();
        var vinculos = N("cursos", "creados") + N("cursos", "vinculados") + N("estudiantes", "creados") + N("estudiantes", "vinculados") + N("matriculas", "creadas");
        return $"{N("cursos", "creados")}|{N("estudiantes", "creados")}|{N("matriculas", "creadas")}|{vinculos}";
    }

    public static List<string> Codigos(JsonElement s, string lista) => s.GetProperty(lista).EnumerateArray().Select(x => $"{x.GetProperty("codigo").GetString()}:{x.GetProperty("idExterno").GetString()}").ToList();

    /// <summary>Sin correos ni números de cuenta.</summary>
    public static void SinDatosPersonales(string texto)
    {
        Assert.DoesNotContain("@", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO-0", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO-1", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("QAC-0", texto, StringComparison.Ordinal);
    }
}
