using System.Globalization;
using System.Net;
using System.Text.Json;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.IntegrationTests.Soporte;
using AulaCheck.Pruebas.Compartido;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 5, end to end contra AulaCheckDB: sincronización con el SIMULADOR de Canvas.
/// <para>
/// LÍNEA BASE DINÁMICA (decisión del coordinador): las pruebas funcionan sobre la base recién sembrada y sobre la base
/// con el periodo 2026-III ya sincronizado (estado que conservará AulaCheckDB tras el cierre de la fase). Cada prueba
/// toma la línea base (Id máximos, estados de las matrículas y huella), y en <c>finally</c> borra SOLO lo que tenga un Id
/// mayor y restaura los estados: nunca toca los datos de una sincronización real anterior. La huella final debe ser
/// idéntica a la inicial.
/// </para>
/// <para>
/// Con <c>simularSincronizado = true</c> sobre una base recién sembrada, la prueba primero sincroniza el periodo por
/// defecto (hace de "sincronización real"), toma una línea base INTERIOR, ejecuta el cuerpo y comprueba que la limpieza
/// interior deja intactos los datos de esa sincronización; después la limpieza exterior lo deja todo como estaba.
/// </para>
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class SincronizacionCanvasE2ETests(AulaCheckDbE2EFixture fixture, ITestOutputHelper output)
{
    private const string PrimeraPura = "1|0|3|1 / 5|0|10|0 / 11|0|0|23|2";
    private const string SinCambios = "0|0|4|1 / 0|0|15|0 / 0|0|0|34|2";
    private const string SinCambiosQa = "0|0|6|1 / 0|0|17|0 / 0|0|0|37|2";

    private static readonly string[] MatriculasNuevas =
        new[] { 4023, 4024, 4025, 4026, 4027, 4028, 4029, 4030, 4031, 4033, 4034 }.Select(n => $"SIM-CANVAS-ENR-{n}").ToArray();

    private sealed class Contexto(string token, LineaBase lineaBase, Lazy<string> carpetaQa)
    {
        public string Token { get; } = token;

        public LineaBase Base { get; } = lineaBase;

        public bool Sincronizado => Base.Sincronizado;

        /// <summary>Ruta de la instantánea extendida de QA (se crea la primera vez y se borra al terminar).</summary>
        public string RutaQa => carpetaQa.Value;

        /// <summary>1.ª sincronización del periodo por defecto en el estado de la línea base.</summary>
        public string Primera => Sincronizado ? SinCambios : PrimeraPura;

        /// <summary>1.ª sincronización de la instantánea extendida de QA en el estado de la línea base.</summary>
        public string PrimeraQa => Sincronizado ? "2|0|4|1 / 2|0|15|0 / 2|0|0|35|2" : "3|0|3|1 / 7|0|10|0 / 13|0|0|24|2";

        public async Task<(HttpStatusCode Codigo, JsonElement Json, string Texto)> SincronizarAsync(string? ruta = null, CanvasE2EFactory? factory = null)
        {
            var propia = factory is null ? new CanvasE2EFactory(ruta) : null;
            try
            {
                using var client = (factory ?? propia!).CreateClient();
                return await CanvasE2E.PostAsync(client, Token);
            }
            finally
            {
                if (propia is not null)
                {
                    await propia.DisposeAsync();
                }
            }
        }

        public async Task<JsonElement> SincronizarExitosaAsync(string resumen, string? ruta = null, CanvasE2EFactory? factory = null)
        {
            var (c, s, t) = await SincronizarAsync(ruta, factory);
            Assert.True(c == HttpStatusCode.Created, t);
            Exitosa(s, resumen);
            return s;
        }
    }

    private async Task ConLimpiezaAsync(bool simularSincronizado, Func<Contexto, Task> prueba)
    {
        _ = fixture;
        await AulaCheckDbE2EFixture.BorrarRestosQaAsync(); // usuarios [QA] de una ejecución interrumpida (por patrón)
        await CanvasE2E.TomarLineaBaseAsync(); // falla sin escribir si el estado no es uno de los dos conocidos
        var huellaSinAdmin = await CanvasE2E.HuellaAsync();
        var carpeta = new Lazy<string>(InstantaneaQa.Crear);
        var (adminId, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Administrador);
        LineaBase? exterior = null;
        try
        {
            exterior = await CanvasE2E.TomarLineaBaseAsync(); // con el Administrador temporal ya creado
            string token;
            await using (var f = new CanvasE2EFactory())
            {
                using var client = f.CreateClient();
                token = await Http.TokenAsync(client, email, password);
            }

            if (simularSincronizado && !exterior.Sincronizado)
            {
                // "Sincronización real" simulada, que la limpieza interior no debe tocar.
                await new Contexto(token, exterior, carpeta).SincronizarExitosaAsync(PrimeraPura);
                var interior = await CanvasE2E.TomarLineaBaseAsync();
                Assert.True(interior.Sincronizado);
                try
                {
                    await prueba(new Contexto(token, interior, carpeta));
                }
                finally
                {
                    await CanvasE2E.LimpiarAsync(interior);
                    await CanvasE2E.VerificarIntegridadAsync(interior); // los datos de la sincronización "real" siguen intactos
                }
            }
            else
            {
                await prueba(new Contexto(token, exterior, carpeta));
            }
        }
        finally
        {
            Exception? canvas = null;
            try
            {
                if (exterior is not null)
                {
                    await CanvasE2E.LimpiarAsync(exterior);
                    await CanvasE2E.VerificarIntegridadAsync(exterior);
                }
            }
            catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or TimeoutException or Xunit.Sdk.XunitException)
            {
                canvas = ex;
            }

            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(adminId);
            if (carpeta.IsValueCreated)
            {
                CarpetaTemporalQa.Borrar(carpeta.Value);
            }

            if (canvas is not null)
            {
                throw canvas;
            }

            Assert.Equal(huellaSinAdmin, await CanvasE2E.HuellaAsync()); // idéntica a la de antes de empezar
        }
    }

    private static void Exitosa(JsonElement s, string resumen)
    {
        Assert.Equal("Exitosa", s.GetProperty("resultado").GetString());
        Assert.Equal(resumen, CanvasE2E.Resumen(s));
        Assert.Equal(JsonValueKind.String, s.GetProperty("finUtc").ValueKind);
    }

    private static async Task<string> BitacoraAsync(int id)
    {
        var f = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT Proveedor, Tipo, Resultado, FinUtc, InicioUtc, Detalle FROM integracion.Sincronizaciones WHERE Id = @id", ("@id", id)));
        Assert.Equal(("CanvasSimulator", "Academica"), ((string)f["Proveedor"]!, (string)f["Tipo"]!));
        Assert.NotNull(f["FinUtc"]);
        Assert.True((DateTime)f["FinUtc"]! >= (DateTime)f["InicioUtc"]!);
        return $"{f["Resultado"]}|{f["Detalle"]}";
    }

    private static async Task<int> UltimaBitacoraAsync()
        => Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT MAX(Id) AS id FROM integracion.Sincronizaciones"))["id"], CultureInfo.InvariantCulture);

    // =================================================================================================
    // 1.ª sincronización, IDEMPOTENCIA (2.ª y 3.ª) y reinicio
    // =================================================================================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PrimeraSincronizacion_Idempotencia_YReinicio(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var b = ctx.Base;
        var ids = new List<int>();
        await using (var f = new CanvasE2EFactory())
        {
            var (c1, s1, t1) = await ctx.SincronizarAsync(factory: f);
            Assert.True(c1 == HttpStatusCode.Created, t1);
            Exitosa(s1, ctx.Primera);
            Assert.Equal(new[] { "DOCENTE_NO_ENCONTRADO:SIM-CANVAS-COURSE-1005" }, CanvasE2E.Codigos(s1, "errores"));
            Assert.Equal(new[] { "DIFERENCIA_DATOS:SIM-CANVAS-USER-2010" }, CanvasE2E.Codigos(s1, "advertencias"));
            CanvasE2E.SinDatosPersonales(t1);
            ids.Add(s1.GetProperty("id").GetInt32());
            Assert.Equal(CanvasE2E.FilasSegunResumen(s1) + "|1", await CanvasE2E.NuevasAsync(b));

            if (!ctx.Sincronizado)
            {
                var asignatura = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("""
                    SELECT a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.Activa, u.Email
                    FROM academico.Asignaturas a JOIN academico.Docentes d ON d.Id = a.DocenteId JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId
                    WHERE a.Id > @a
                    """, ("@a", b.MaxAsignaturas)));
                Assert.Equal(("DEMO-IS1", "[DEMO] Ingeniería de Software I", "DEMO", "2026-III", true, "docente02@demo.aulacheck.test"),
                    ((string)asignatura["Codigo"]!, (string)asignatura["Nombre"]!, (string)asignatura["Seccion"]!, (string)asignatura["Periodo"]!, (bool)asignatura["Activa"]!, (string)asignatura["Email"]!));
                Assert.Equal(1, await CanvasE2E.ContarAsync(
                    "SELECT COUNT(*) AS n FROM integracion.VinculosExternos WHERE TipoEntidad = N'Asignatura' AND IdExterno = N'SIM-CANVAS-COURSE-1004' AND EntidadId = @id",
                    ("@id", asignatura["Id"]!)));
                var estudiantes = await AulaCheckDbE2EFixture.ConsultarAsync("""
                    SELECT e.NumeroCuenta, e.EmailInstitucional, e.Activo, e.UsuarioId, v.IdExterno
                    FROM academico.Estudiantes e
                    LEFT JOIN integracion.VinculosExternos v ON v.Proveedor = N'CanvasSimulator' AND v.TipoEntidad = N'Estudiante' AND v.EntidadId = e.Id
                    WHERE e.Id > @e ORDER BY e.NumeroCuenta
                    """, ("@e", b.MaxEstudiantes));
                Assert.Equal(
                    Enumerable.Range(1, 5).Select(i => $"DEMO-100{i}|estudiante1{i}@demo.aulacheck.test|True||SIM-CANVAS-USER-300{i}"),
                    estudiantes.Select(e => $"{e["NumeroCuenta"]}|{e["EmailInstitucional"]}|{e["Activo"]}|{e["UsuarioId"]}|{e["IdExterno"]}"));
                var matriculas = await AulaCheckDbE2EFixture.ConsultarAsync("""
                    SELECT m.Estado, v.IdExterno FROM academico.Matriculas m
                    LEFT JOIN integracion.VinculosExternos v ON v.Proveedor = N'CanvasSimulator' AND v.TipoEntidad = N'Matricula' AND v.EntidadId = m.Id
                    WHERE m.Id > @m
                    """, ("@m", b.MaxMatriculas));
                Assert.All(matriculas, m => Assert.Equal("Activa", m["Estado"]));
                Assert.Equal(MatriculasNuevas, matriculas.Select(m => (string)m["IdExterno"]!).Order(StringComparer.Ordinal));
            }

            Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM integracion.VinculosExternos WHERE TipoEntidad = N'Matricula' AND EntidadId <= 22"));
            Assert.Equal("[DEMO] Jorge Martínez Ruiz", (string)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT NombreCompleto FROM academico.Estudiantes WHERE Id = 10"))["NombreCompleto"]!);
            var bitacora = await BitacoraAsync(ids[0]);
            Assert.StartsWith("Exitosa|", bitacora, StringComparison.Ordinal);
            using (var detalle = JsonDocument.Parse(bitacora["Exitosa|".Length..]))
            {
                Assert.Equal(new[] { "advertencias", "errores", "periodo", "resumen" }, Http.Propiedades(detalle.RootElement));
                Assert.Equal("2026-III", detalle.RootElement.GetProperty("periodo").GetString());
                CanvasE2E.SinDatosPersonales(bitacora);
            }

            // IDEMPOTENCIA: 2.ª y 3.ª, todo sinCambios y la huella académica y de vínculos idéntica.
            var huella1 = await CanvasE2E.HuellaSinBitacoraAsync();
            for (var vez = 2; vez <= 3; vez++)
            {
                var s = await ctx.SincronizarExitosaAsync(SinCambios, factory: f);
                Assert.Equal(new[] { "DOCENTE_NO_ENCONTRADO:SIM-CANVAS-COURSE-1005" }, CanvasE2E.Codigos(s, "errores"));
                Assert.Equal(huella1, await CanvasE2E.HuellaSinBitacoraAsync());
                ids.Add(s.GetProperty("id").GetInt32());
            }
        }

        // Reinicio: una NUEVA instancia de la API lee las bitácoras.
        await using (var nueva = new CanvasE2EFactory())
        {
            using var client = nueva.CreateClient();
            var (cl, lista) = await CanvasE2E.GetAsync(client, ctx.Token, CanvasE2E.Ruta + "?tamano=3");
            Assert.Equal(HttpStatusCode.OK, cl);
            Assert.Equal(ids.AsEnumerable().Reverse(), lista.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
            Assert.Equal(b.FilasBitacora + 3, lista.GetProperty("total").GetInt32());
            var (cg, primera) = await CanvasE2E.GetAsync(client, ctx.Token, $"{CanvasE2E.Ruta}/{ids[0]}");
            Assert.Equal(HttpStatusCode.OK, cg);
            Exitosa(primera, ctx.Primera);
            var (c404, _) = await CanvasE2E.GetAsync(client, ctx.Token, $"{CanvasE2E.Ruta}/{ids[^1] + 100000}");
            Assert.Equal(HttpStatusCode.NotFound, c404);
        }
    });

    // =================================================================================================
    // Escenarios que abortan
    // =================================================================================================

    [Theory]
    [InlineData("incompleto", "INSTANTANEA_INCOMPLETA", false, false)]
    [InlineData("totales-incorrectos", "TOTALES_NO_COINCIDEN", false, false)]
    [InlineData("json-invalido", "LECTURA_FALLIDA", false, false)]
    [InlineData("periodo-distinto", "PERIODO_NO_COINCIDE", false, false)]
    [InlineData("sin-cursos", "SIN_CURSOS", false, false)]
    [InlineData("ids-duplicados", "ID_EXTERNO_DUPLICADO", false, false)]
    [InlineData("referencia-inexistente", "REFERENCIA_INEXISTENTE", false, false)]
    [InlineData("incompleto", "INSTANTANEA_INCOMPLETA", true, false)]
    [InlineData("sin-cursos", "SIN_CURSOS", true, false)]
    [InlineData("json-invalido", "LECTURA_FALLIDA", true, false)]
    [InlineData("totales-incorrectos", "TOTALES_NO_COINCIDEN", false, true)]
    [InlineData("periodo-distinto", "PERIODO_NO_COINCIDE", false, true)]
    [InlineData("sin-cursos", "SIN_CURSOS", false, true)]
    [InlineData("ids-duplicados", "ID_EXTERNO_DUPLICADO", false, true)]
    [InlineData("referencia-inexistente", "REFERENCIA_INEXISTENTE", false, true)]
    public Task EscenarioQueAborta_Fallida_SinCambiosAcademicos(string escenario, string codigo, bool despuesDeUnaPrimera, bool simularSincronizado)
        => ConLimpiezaAsync(simularSincronizado, async ctx =>
        {
            if (despuesDeUnaPrimera)
            {
                await ctx.SincronizarExitosaAsync(ctx.Primera);
            }

            var antes = await CanvasE2E.HuellaSinBitacoraAsync();
            var (codigoHttp, s, texto) = await ctx.SincronizarAsync(CanvasE2E.Escenario(escenario));

            Assert.True(codigoHttp == HttpStatusCode.Created, texto);
            Assert.Equal("Fallida", s.GetProperty("resultado").GetString());
            Assert.Contains(s.GetProperty("errores").EnumerateArray(), e => e.GetProperty("codigo").GetString() == codigo);
            Assert.Equal("0|0|0|0 / 0|0|0|0 / 0|0|0|0|0", CanvasE2E.Resumen(s));
            CanvasE2E.SinDatosPersonales(texto);
            Assert.DoesNotContain(":\\\\", texto, StringComparison.Ordinal);
            Assert.Equal(antes, await CanvasE2E.HuellaSinBitacoraAsync());
            var bitacora = await BitacoraAsync(s.GetProperty("id").GetInt32());
            Assert.StartsWith("Fallida|", bitacora, StringComparison.Ordinal);
            Assert.Contains(codigo, bitacora, StringComparison.Ordinal);
        });

    // =================================================================================================
    // conflicto-identidad (D5-1 corregido) y retiro-masivo (O5-2 corregido)
    // =================================================================================================

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public Task ConflictoIdentidad_Exitosa_OmiteA3006_SinTocarALosDemo(bool despuesDelPorDefecto, bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        if (despuesDelPorDefecto)
        {
            await ctx.SincronizarExitosaAsync(ctx.Primera);
        }

        var sincronizado = ctx.Sincronizado || despuesDelPorDefecto;
        var demo34 = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS h FROM academico.Estudiantes WHERE Id IN (3, 4)");
        var s = await ctx.SincronizarExitosaAsync(
            sincronizado ? "0|0|4|1 / 0|0|13|1 / 0|0|0|29|3" : "1|0|3|1 / 5|0|8|1 / 11|0|0|18|3",
            CanvasE2E.Escenario("conflicto-identidad"));
        Assert.Equal(
            new[] { "CONFLICTO_IDENTIDAD:SIM-CANVAS-USER-3006", "DOCENTE_NO_ENCONTRADO:SIM-CANVAS-COURSE-1005" },
            CanvasE2E.Codigos(s, "errores").Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "DIFERENCIA_DATOS:SIM-CANVAS-USER-2010" }, CanvasE2E.Codigos(s, "advertencias"));
        CanvasE2E.SinDatosPersonales(JsonSerializer.Serialize(s));
        Assert.Equal(demo34[0]["h"], (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS h FROM academico.Estudiantes WHERE Id IN (3, 4)"))[0]["h"]);
        Assert.Equal(1, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta = N'DEMO-0003'"));
        Assert.Equal(1, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE EmailInstitucional = N'estudiante04@demo.aulacheck.test'"));
        Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE Estado <> N'Activa'"));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RetiroMasivo_UmbralBloqueaIS1_NoRetiraLaManual_YLuegoSeReactivan(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        await ctx.SincronizarExitosaAsync(ctx.Primera);

        var s = await ctx.SincronizarExitosaAsync("0|0|4|1 / 0|0|15|0 / 0|0|4|25|7", CanvasE2E.Escenario("retiro-masivo"));
        Assert.Equal(new[] { "DOCENTE_NO_ENCONTRADO:SIM-CANVAS-COURSE-1005" }, CanvasE2E.Codigos(s, "errores"));
        Assert.Equal(
            new[] { "DIFERENCIA_DATOS:SIM-CANVAS-USER-2010", "RETIRO_MASIVO_BLOQUEADO:SIM-CANVAS-COURSE-1004" },
            CanvasE2E.Codigos(s, "advertencias").Order(StringComparer.Ordinal));
        var estados = (await AulaCheckDbE2EFixture.ConsultarAsync("""
            SELECT v.IdExterno, m.Estado FROM academico.Matriculas m
            JOIN integracion.VinculosExternos v ON v.Proveedor = N'CanvasSimulator' AND v.TipoEntidad = N'Matricula' AND v.EntidadId = m.Id
            """)).ToDictionary(f => (string)f["IdExterno"]!, f => (string)f["Estado"]!);
        Assert.Equal(new[] { 4023, 4024, 4025, 4026 }.Select(n => $"SIM-CANVAS-ENR-{n}"), estados.Where(e => e.Value == "Retirada").Select(e => e.Key).Order(StringComparer.Ordinal));
        foreach (var n in new[] { 4028, 4030, 4031, 4033, 4034 })
        {
            Assert.Equal("Activa", estados[$"SIM-CANVAS-ENR-{n}"]);
        }

        Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE Id <= 22 AND Estado <> N'Activa'")); // la manual 4001 no se retira

        var huella = await CanvasE2E.HuellaSinBitacoraAsync();
        await ctx.SincronizarExitosaAsync("0|0|4|1 / 0|0|15|0 / 0|0|0|28|7", CanvasE2E.Escenario("retiro-masivo"));
        Assert.Equal(huella, await CanvasE2E.HuellaSinBitacoraAsync());

        await ctx.SincronizarExitosaAsync("0|0|4|1 / 0|0|15|0 / 0|4|0|30|2");
        Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE Estado <> N'Activa'"));
    });

    // =================================================================================================
    // Concurrencia
    // =================================================================================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Concurrencia_OchoPostSimultaneos_UnaAplica_SinDuplicadosNi500(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        const int n = 8;
        for (var ronda = 1; ronda <= 3; ronda++)
        {
            await using var f = new CanvasE2EFactory(ctx.RutaQa);
            var clientes = Enumerable.Range(0, n).Select(_ => f.CreateClient()).ToList();
            using var inicio = new ManualResetEventSlim(false);
            var tareas = clientes.Select(cl => Task.Run(async () =>
            {
                inicio.Wait();
                return await CanvasE2E.PostAsync(cl, ctx.Token);
            })).ToList();
            inicio.Set();
            var resultados = await Task.WhenAll(tareas);
            foreach (var cl in clientes)
            {
                cl.Dispose();
            }

            output.WriteLine($"Ronda {ronda} (sincronizado {ctx.Sincronizado}): " + string.Join(" ; ", resultados.Select(r => (int)r.Codigo + (r.Codigo == HttpStatusCode.Created ? " " + CanvasE2E.Resumen(r.Json) : string.Empty))));
            Assert.All(resultados, r => Assert.True(r.Codigo is HttpStatusCode.Created or HttpStatusCode.Conflict, $"{(int)r.Codigo}: {r.Texto}"));
            var creadas = resultados.Where(r => r.Codigo == HttpStatusCode.Created).Select(r => r.Json).ToList();
            Assert.All(creadas, s => Assert.Equal("Exitosa", s.GetProperty("resultado").GetString()));
            var aplicada = Assert.Single(creadas, s => CanvasE2E.Resumen(s) == ctx.PrimeraQa);
            Assert.All(creadas.Where(s => CanvasE2E.Resumen(s) != ctx.PrimeraQa), s => Assert.Equal(SinCambiosQa, CanvasE2E.Resumen(s)));

            // Ningún duplicado: las filas de UNA sola sincronización, más las n bitácoras.
            Assert.Equal(CanvasE2E.FilasSegunResumen(aplicada) + "|" + n, await CanvasE2E.NuevasAsync(ctx.Base));
            Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM integracion.Sincronizaciones WHERE Id > @s AND (Resultado = N'EnCurso' OR FinUtc IS NULL)", ("@s", ctx.Base.MaxSincronizaciones)));
            Assert.Equal(creadas.Count, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM integracion.Sincronizaciones WHERE Id > @s AND Resultado = N'Exitosa'", ("@s", ctx.Base.MaxSincronizaciones)));

            await CanvasE2E.LimpiarAsync(ctx.Base);
            await CanvasE2E.VerificarIntegridadAsync(ctx.Base);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Concurrencia_CrudSimultaneo_EstudianteConLaMismaCuenta_ResultadoConsistente(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var desfases = new[] { 0, 0, 5, 15, 30, 60 };
        for (var ronda = 0; ronda < desfases.Length; ronda++)
        {
            await using var f = new CanvasE2EFactory(ctx.RutaQa);
            using var clienteSync = f.CreateClient();
            using var clienteCrud = f.CreateClient();
            var sync = Task.Run(() => CanvasE2E.PostAsync(clienteSync, ctx.Token));
            var desfase = desfases[ronda];
            var crud = Task.Run(async () =>
            {
                await Task.Delay(desfase);
                using var r = await Academico.GestionHttp.EnviarAsync(clienteCrud, "POST", "/api/estudiantes", ctx.Token,
                    $$"""{"numeroCuenta":"{{InstantaneaQa.CuentaQa1}}","nombreCompleto":"[QA] Carrera con la sincronizacion","emailInstitucional":"qa-carrera@qa.aulacheck.test"}""");
                return (r.StatusCode, await r.Content.ReadAsStringAsync());
            });
            var (cs, s, ts) = await sync;
            var (cc, tc) = await crud;
            output.WriteLine($"Ronda {ronda} (desfase {desfase} ms, sincronizado {ctx.Sincronizado}): sync {(int)cs} {(cs == HttpStatusCode.Created ? s.GetProperty("resultado").GetString() + " " + CanvasE2E.Resumen(s) : ts)} ; CRUD {(int)cc}");

            Assert.True(cs == HttpStatusCode.Created, ts);
            Assert.True(cc is HttpStatusCode.Created or HttpStatusCode.Conflict, $"CRUD: {(int)cc} {tc}");
            Assert.Equal(1, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta = @c", ("@c", InstantaneaQa.CuentaQa1)));
            if (s.GetProperty("resultado").GetString() == "Exitosa")
            {
                // O creó al estudiante (y el CRUD dio 409) o lo VINCULÓ (ganó el CRUD).
                var vinculado = cc == HttpStatusCode.Created;
                Assert.Equal(vinculado ? 1 : 0, s.GetProperty("resumen").GetProperty("estudiantes").GetProperty("vinculados").GetInt32());
                var filas = CanvasE2E.FilasSegunResumen(s).Split('|').Select(int.Parse).ToArray();
                Assert.Equal($"{filas[0]}|{filas[1] + (vinculado ? 1 : 0)}|{filas[2]}|{filas[3]}|1", await CanvasE2E.NuevasAsync(ctx.Base));
                Assert.Equal(1, await CanvasE2E.ContarAsync(
                    "SELECT COUNT(*) AS n FROM integracion.VinculosExternos v JOIN academico.Estudiantes e ON e.Id = v.EntidadId WHERE v.TipoEntidad = N'Estudiante' AND v.IdExterno = @u AND e.NumeroCuenta = @c",
                    ("@u", InstantaneaQa.UsuarioQa1), ("@c", InstantaneaQa.CuentaQa1)));
            }
            else
            {
                // Rollback TOTAL: solo queda el estudiante del CRUD y la bitácora.
                Assert.Equal(HttpStatusCode.Created, cc);
                Assert.Equal(new[] { "CONFLICTO_CONCURRENTE:" }, CanvasE2E.Codigos(s, "errores"));
                Assert.Equal("0|1|0|0|1", await CanvasE2E.NuevasAsync(ctx.Base));
            }

            await CanvasE2E.LimpiarAsync(ctx.Base);
            await CanvasE2E.VerificarIntegridadAsync(ctx.Base);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Concurrencia_EdicionManualForzada_ConflictoConcurrente_RollbackTotal(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var antes = await CanvasE2E.HuellaSinBitacoraAsync();
        var insercion = new InsercionConcurrente();
        await using (var f = new CanvasE2EFactory(ctx.RutaQa, insercion))
        {
            var (c, s, texto) = await ctx.SincronizarAsync(factory: f);
            Assert.True(c == HttpStatusCode.Created, texto);
            Assert.Equal(1, insercion.Disparos);
            Assert.Equal("Fallida", s.GetProperty("resultado").GetString());
            Assert.Equal(new[] { "CONFLICTO_CONCURRENTE:" }, CanvasE2E.Codigos(s, "errores"));
            CanvasE2E.SinDatosPersonales(texto);
            Assert.All(f.Logs.Entradas, l => Assert.DoesNotContain(InstantaneaQa.CuentaQa1, l.TextoCompleto, StringComparison.Ordinal));
        }

        Assert.Equal("0|1|0|0|1", await CanvasE2E.NuevasAsync(ctx.Base)); // solo el estudiante "manual" y la bitácora
        Assert.NotEqual(antes, await CanvasE2E.HuellaSinBitacoraAsync());

        // La siguiente sincronización VINCULA al estudiante manual y aplica el resto.
        var s2 = await ctx.SincronizarExitosaAsync(ctx.Sincronizado ? "2|0|4|1 / 1|1|15|0 / 2|0|0|35|2" : "3|0|3|1 / 6|1|10|0 / 13|0|0|24|2", ctx.RutaQa);
        Assert.Contains($"DIFERENCIA_DATOS:{InstantaneaQa.UsuarioQa1}", CanvasE2E.Codigos(s2, "advertencias"));
    });

    // =================================================================================================
    // Transacción: fallo a mitad de la aplicación, cierre Exitosa rechazado y errores 547
    // =================================================================================================

    [Theory]
    [InlineData(MomentoFallo.Academico, false)]
    [InlineData(MomentoFallo.Vinculos, false)]
    [InlineData(MomentoFallo.CierreExitosa, false)]
    [InlineData(MomentoFallo.Academico, true)]
    [InlineData(MomentoFallo.Vinculos, true)]
    [InlineData(MomentoFallo.CierreExitosa, true)]
    public Task FalloAMitadDeLaAplicacion_Fallida_RollbackTotal_BitacoraCerrada(MomentoFallo momento, bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var antes = await CanvasE2E.HuellaSinBitacoraAsync();
        var guardado = new FalloEnGuardado(momento);
        var cierre = new FalloEnCierreExitosa();
        await using (var f = new CanvasE2EFactory(ctx.RutaQa, guardado, cierre))
        {
            var (c, s, texto) = await ctx.SincronizarAsync(factory: f);
            Assert.True(c == HttpStatusCode.Created, texto);
            Assert.Equal(1, guardado.Disparos + cierre.Disparos);
            Assert.Equal("Fallida", s.GetProperty("resultado").GetString());
            Assert.Equal(new[] { "ERROR_INESPERADO:" }, CanvasE2E.Codigos(s, "errores"));
            Assert.Equal("0|0|0|0 / 0|0|0|0 / 0|0|0|0|0", CanvasE2E.Resumen(s));
            Assert.DoesNotContain("secreto", texto, StringComparison.Ordinal);
            Assert.All(f.Logs.Entradas, l => Assert.DoesNotContain("secreto@qa", l.TextoCompleto, StringComparison.Ordinal));
            Assert.StartsWith("Fallida|", await BitacoraAsync(s.GetProperty("id").GetInt32()), StringComparison.Ordinal);
        }

        Assert.Equal(antes, await CanvasE2E.HuellaSinBitacoraAsync()); // ninguna fila académica ni vínculo parcial
        Assert.Equal("0|0|0|0|1", await CanvasE2E.NuevasAsync(ctx.Base));
        await ctx.SincronizarExitosaAsync(ctx.PrimeraQa, ctx.RutaQa);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CierreExitosaRechazado_OtraPeticionCerroLaBitacora_RollbackTotal_409_SinPisarElCierre(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var antes = await CanvasE2E.HuellaSinBitacoraAsync();
        var otra = new CierreDeOtraPeticion();
        await using (var f = new CanvasE2EFactory(ctx.RutaQa, otra))
        {
            var (c, json, texto) = await ctx.SincronizarAsync(factory: f);
            Assert.True(c == HttpStatusCode.Conflict, texto);
            Assert.Equal(1, otra.Disparos);
            Assert.Equal(409, json.GetProperty("status").GetInt32());
            Assert.Contains(f.Logs.Entradas, l => l.EventoId == 3003);
            Assert.DoesNotContain(f.Logs.Entradas, l => l.EventoId is 3004 or 3008);
        }

        // Nunca se confirman cambios académicos con una bitácora que no sea Exitosa.
        Assert.Equal(antes, await CanvasE2E.HuellaSinBitacoraAsync());
        Assert.Equal("0|0|0|0|1", await CanvasE2E.NuevasAsync(ctx.Base));
        var bitacora = await BitacoraAsync(await UltimaBitacoraAsync());
        Assert.StartsWith("Fallida|", bitacora, StringComparison.Ordinal);
        Assert.Contains(CierreDeOtraPeticion.Marca, bitacora, StringComparison.Ordinal); // el cierre de la otra petición no se pisó
        Assert.DoesNotContain("SINCRONIZACION_EN_CURSO", bitacora, StringComparison.Ordinal);

        await ctx.SincronizarExitosaAsync(ctx.PrimeraQa, ctx.RutaQa);
    });

    [Theory]
    [InlineData(TipoViolacion.ClaveForanea, "CONFLICTO_CONCURRENTE", false)]
    [InlineData(TipoViolacion.Check, "ERROR_INESPERADO", false)]
    [InlineData(TipoViolacion.ClaveForanea, "CONFLICTO_CONCURRENTE", true)]
    [InlineData(TipoViolacion.Check, "ERROR_INESPERADO", true)]
    public Task Error547_FkEsConflictoConcurrente_CheckEsErrorInesperadoSinDetalles(TipoViolacion tipo, string codigo, bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        var antes = await CanvasE2E.HuellaSinBitacoraAsync();
        var violacion = new Violacion547(tipo);
        await using (var f = new CanvasE2EFactory(ctx.RutaQa, violacion))
        {
            var (c, s, texto) = await ctx.SincronizarAsync(factory: f);
            Assert.True(c == HttpStatusCode.Created, texto);
            Assert.Equal(1, violacion.Disparos);
            Assert.Equal("Fallida", s.GetProperty("resultado").GetString());
            Assert.Equal(new[] { codigo + ":" }, CanvasE2E.Codigos(s, "errores"));
            foreach (var prohibido in new[] { "CK_", "FK_", "Matriculas", "2000000000" })
            {
                Assert.DoesNotContain(prohibido, texto, StringComparison.Ordinal);
            }

            // Fase 7 (corrección de una prueba intermitente): "547" se busca como número de error, no dentro de las
            // fracciones de segundo de los instantes ni dentro de otros números (p. ej. "…20.9315472Z").
            var sinInstantes = System.Text.RegularExpressions.Regex.Replace(texto, "\"\\d{4}-\\d{2}-\\d{2}T[^\"]*\"", "\"\"");
            Assert.DoesNotMatch("(?<![0-9])547(?![0-9])", sinInstantes);

            var servicio = f.Logs.Entradas.Where(l => l.Categoria.EndsWith("SincronizacionCanvasService", StringComparison.Ordinal)).ToList();
            Assert.Contains(servicio, l => l.EventoId == (tipo == TipoViolacion.ClaveForanea ? 3005 : 3006));
            Assert.All(servicio, l => Assert.DoesNotContain("CK_", l.TextoCompleto, StringComparison.Ordinal));
            Assert.All(servicio, l => Assert.DoesNotContain("FK_", l.TextoCompleto, StringComparison.Ordinal));
        }

        Assert.Equal(antes, await CanvasE2E.HuellaSinBitacoraAsync());
        Assert.Equal("0|0|0|0|1", await CanvasE2E.NuevasAsync(ctx.Base));
    });

    // =================================================================================================
    // Bitácora: cierres condicionales (repositorio real) e interrumpidas
    // =================================================================================================

    [Fact]
    public Task Bitacora_CierresCondicionales_UnCierreNoPisaAOtro() => ConLimpiezaAsync(false, async _ =>
    {
        const string Tipo = "QA-Bitacora";
        await using var f = new CanvasE2EFactory();
        var inicio = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc);

        async Task<int> NuevaAsync()
        {
            using var scope = f.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>().RegistrarInicioAsync("CanvasSimulator", Tipo, inicio, """{"periodo":"QA"}""");
        }

        async Task<bool> CerrarAsync(int id, ResultadoSincronizacion r, string detalle, DateTime? fin = null)
        {
            using var scope = f.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>().CerrarAsync(id, r, fin ?? inicio.AddMinutes(1), detalle);
        }

        async Task<string> FilaAsync(int id)
        {
            var fila = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Resultado, FinUtc, Detalle FROM integracion.Sincronizaciones WHERE Id = @id", ("@id", id)));
            return $"{fila["Resultado"]}|{((DateTime?)fila["FinUtc"])?.ToString("O", CultureInfo.InvariantCulture)}|{fila["Detalle"]}";
        }

        // 1. El primer cierre gana; los siguientes devuelven false y no cambian nada.
        var a = await NuevaAsync();
        Assert.True(await CerrarAsync(a, ResultadoSincronizacion.Fallida, " A "));
        var tras = await FilaAsync(a);
        Assert.StartsWith("Fallida|", tras, StringComparison.Ordinal);
        Assert.EndsWith("|A", tras, StringComparison.Ordinal); // detalle recortado
        Assert.False(await CerrarAsync(a, ResultadoSincronizacion.Exitosa, "B"));
        Assert.False(await CerrarAsync(a, ResultadoSincronizacion.Fallida, "C"));
        Assert.Equal(tras, await FilaAsync(a));

        // 2. Diez cierres simultáneos sobre la misma fila: exactamente uno afecta a la fila.
        var b = await NuevaAsync();
        var resultados = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() =>
            CerrarAsync(b, i % 2 == 0 ? ResultadoSincronizacion.Exitosa : ResultadoSincronizacion.Fallida, $"#{i}"))));
        Assert.Single(resultados, x => x);
        var ganador = Array.IndexOf(resultados, true);
        var filaB = await FilaAsync(b);
        Assert.EndsWith($"|#{ganador}", filaB, StringComparison.Ordinal);
        Assert.StartsWith(ganador % 2 == 0 ? "Exitosa|" : "Fallida|", filaB, StringComparison.Ordinal);

        // 3. Fin anterior al inicio → fin = inicio (calculado en SQL).
        var c = await NuevaAsync();
        Assert.True(await CerrarAsync(c, ResultadoSincronizacion.Exitosa, "{}", inicio.AddDays(-1)));
        Assert.Contains("|" + inicio.ToString("O", CultureInfo.InvariantCulture).Replace("Z", string.Empty, StringComparison.Ordinal), await FilaAsync(c), StringComparison.Ordinal);

        // 4. Una entidad rastreada con valores viejos no reescribe la fila tras el cierre (deja de rastrearse).
        var d = await NuevaAsync();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AulaCheckDbContext>();
            var rastreada = await db.Sincronizaciones.SingleAsync(s => s.Id == d);
            rastreada.RegistrarDetalle("""{"periodo":"VIEJO"}"""); // queda Modified con Resultado EnCurso
            Assert.True(await scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>().CerrarAsync(d, ResultadoSincronizacion.Fallida, inicio.AddMinutes(1), "X"));
            Assert.Equal(EntityState.Detached, db.Entry(rastreada).State);
            await db.SaveChangesAsync();
        }

        Assert.StartsWith("Fallida|", await FilaAsync(d), StringComparison.Ordinal);
        Assert.EndsWith("|X", await FilaAsync(d), StringComparison.Ordinal);

        // 5. MarcarInterrumpidas solo cierra las que siguen EnCurso y no pisa las ya cerradas.
        var e = await NuevaAsync();
        using (var scope = f.Services.CreateScope())
        {
            var marcadas = await scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>()
                .MarcarInterrumpidasAsync(Tipo, 0, inicio.AddMinutes(2), anterior => """{"interrumpida":true}""");
            Assert.Equal(1, marcadas);
        }

        Assert.EndsWith("""|{"interrumpida":true}""", await FilaAsync(e), StringComparison.Ordinal);
        Assert.Equal(tras, await FilaAsync(a));
        Assert.EndsWith("|X", await FilaAsync(d), StringComparison.Ordinal);

        // 6. Validaciones del cierre.
        using (var scope = f.Services.CreateScope())
        {
            var bitacora = scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => bitacora.CerrarAsync(e, ResultadoSincronizacion.EnCurso, inicio, "{}"));
            await Assert.ThrowsAsync<ArgumentException>(() => bitacora.CerrarAsync(e, ResultadoSincronizacion.Fallida, inicio, "  "));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task BitacoraEnCursoVieja_LaSiguienteLaMarcaInterrumpida(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        await CanvasE2E.EjecutarAsync("""
            INSERT INTO integracion.Sincronizaciones (Proveedor, Tipo, InicioUtc, FinUtc, Resultado, Detalle)
            VALUES (N'CanvasSimulator', N'Academica', '2020-01-01T00:00:00', NULL, N'EnCurso', N'{"periodo":"2026-II","resumen":null,"errores":[],"advertencias":[]}'),
                   (N'CanvasSimulator', N'OtroTipoQA', '2020-01-01T00:00:00', NULL, N'EnCurso', NULL);
            """);
        var vieja = Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT Id FROM integracion.Sincronizaciones WHERE Tipo = N'Academica' AND Id > @s", ("@s", ctx.Base.MaxSincronizaciones)))["Id"], CultureInfo.InvariantCulture);

        // Una que aborta en la validación no toma el bloqueo: la vieja sigue EnCurso.
        var (ca, sa, ta) = await ctx.SincronizarAsync(CanvasE2E.Escenario("incompleto"));
        Assert.True(ca == HttpStatusCode.Created, ta);
        Assert.Equal("Fallida", sa.GetProperty("resultado").GetString());
        Assert.Equal(1, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM integracion.Sincronizaciones WHERE Id = @id AND Resultado = N'EnCurso'", ("@id", vieja)));

        await ctx.SincronizarExitosaAsync(ctx.Primera);
        var bitacora = await BitacoraAsync(vieja);
        Assert.StartsWith("Fallida|", bitacora, StringComparison.Ordinal);
        Assert.Contains("INTERRUMPIDA", bitacora, StringComparison.Ordinal);
        Assert.Contains("\"periodo\":\"2026-II\"", bitacora, StringComparison.Ordinal);
        Assert.Equal(1, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM integracion.Sincronizaciones WHERE Tipo = N'OtroTipoQA' AND Resultado = N'EnCurso'"));

        await using var f = new CanvasE2EFactory();
        using var client = f.CreateClient();
        var (cl, lista) = await CanvasE2E.GetAsync(client, ctx.Token, CanvasE2E.Ruta + "?tamano=100");
        Assert.Equal(HttpStatusCode.OK, cl);
        var ultima = lista.GetProperty("items").EnumerateArray().Last();
        Assert.Equal(vieja, ultima.GetProperty("id").GetInt32());
        Assert.Equal(("2026-II", "Fallida"), (ultima.GetProperty("periodo").GetString(), ultima.GetProperty("resultado").GetString()));
    });

    // =================================================================================================
    // Vínculo huérfano y DELETE por la API (O5-3)
    // =================================================================================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task VinculoHuerfano_EstudianteYAsignaturaBorradosPorSql_VinculoInvalido_SinRecrearNi500(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        await ctx.SincronizarExitosaAsync(ctx.PrimeraQa, ctx.RutaQa);

        // 1. El estudiante QA1 (creado por esta prueba) se borra por SQL con sus matrículas y vínculos Matricula.
        Assert.Equal(1, await CanvasE2E.EjecutarAsync(
            """
            SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; BEGIN TRAN;
            DECLARE @id int = (SELECT Id FROM academico.Estudiantes WHERE Id > @e AND NumeroCuenta = @c);
            DELETE v FROM integracion.VinculosExternos v JOIN academico.Matriculas m ON v.TipoEntidad = N'Matricula' AND v.EntidadId = m.Id WHERE m.EstudianteId = @id AND v.Id > @v;
            DELETE FROM academico.Matriculas WHERE EstudianteId = @id AND Id > @m;
            DELETE FROM academico.Estudiantes WHERE Id = @id;
            COMMIT;
            """,
            ("@e", ctx.Base.MaxEstudiantes), ("@c", InstantaneaQa.CuentaQa1), ("@v", ctx.Base.MaxVinculos), ("@m", ctx.Base.MaxMatriculas)) >= 1 ? 1 : 0);

        var huella = await CanvasE2E.HuellaSinBitacoraAsync();
        var s1 = await ctx.SincronizarExitosaAsync("0|0|6|1 / 0|0|16|1 / 0|0|0|35|4", ctx.RutaQa);
        Assert.Contains($"VINCULO_INVALIDO:{InstantaneaQa.UsuarioQa1}", CanvasE2E.Codigos(s1, "errores"));
        Assert.Equal(huella, await CanvasE2E.HuellaSinBitacoraAsync());
        Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta = @c", ("@c", InstantaneaQa.CuentaQa1)));
        output.WriteLine("Huérfano de estudiante: " + CanvasE2E.Resumen(s1) + " " + string.Join(",", CanvasE2E.Codigos(s1, "errores")));

        // 2. El curso QA1 (ya sin matrículas) se borra por SQL.
        await CanvasE2E.EjecutarAsync(
            "DELETE FROM academico.Asignaturas WHERE Id > @a AND Codigo = @c AND NOT EXISTS (SELECT 1 FROM academico.Matriculas m WHERE m.AsignaturaId = academico.Asignaturas.Id);",
            ("@a", ctx.Base.MaxAsignaturas), ("@c", InstantaneaQa.CodigoQa1));
        huella = await CanvasE2E.HuellaSinBitacoraAsync();
        for (var vez = 1; vez <= 2; vez++)
        {
            var s2 = await ctx.SincronizarExitosaAsync("0|0|5|2 / 0|0|16|1 / 0|0|0|35|4", ctx.RutaQa);
            Assert.Contains($"VINCULO_INVALIDO:{InstantaneaQa.CursoQa1}", CanvasE2E.Codigos(s2, "errores"));
            Assert.Equal(huella, await CanvasE2E.HuellaSinBitacoraAsync());
            Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Codigo = @c", ("@c", InstantaneaQa.CodigoQa1)));
            output.WriteLine($"Huérfano de asignatura ({vez}): " + CanvasE2E.Resumen(s2) + " " + string.Join(",", CanvasE2E.Codigos(s2, "errores")));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DeletePorLaApi_EntidadesConVinculoExterno_409_NoDejaHuerfanos(bool simularSincronizado) => ConLimpiezaAsync(simularSincronizado, async ctx =>
    {
        await ctx.SincronizarExitosaAsync(ctx.PrimeraQa, ctx.RutaQa);

        // QA2 (estudiante y curso) no tiene matrículas: su única dependencia es el vínculo externo.
        var estudiante = Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Estudiantes WHERE NumeroCuenta = @c", ("@c", InstantaneaQa.CuentaQa2)))["Id"], CultureInfo.InvariantCulture);
        var asignatura = Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Asignaturas WHERE Codigo = @c", ("@c", InstantaneaQa.CodigoQa2)))["Id"], CultureInfo.InvariantCulture);
        Assert.Equal(0, await CanvasE2E.ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE EstudianteId = @e OR AsignaturaId = @a", ("@e", estudiante), ("@a", asignatura)));
        var huella = await CanvasE2E.HuellaSinBitacoraAsync();

        await using var f = new CanvasE2EFactory();
        using var client = f.CreateClient();
        foreach (var ruta in new[] { $"/api/estudiantes/{estudiante}", $"/api/asignaturas/{asignatura}" })
        {
            using var r = await Academico.GestionHttp.EnviarAsync(client, "DELETE", ruta, ctx.Token);
            var texto = await r.Content.ReadAsStringAsync();
            output.WriteLine($"DELETE {ruta}: {(int)r.StatusCode} {texto}");
            Assert.True(r.StatusCode == HttpStatusCode.Conflict, $"DELETE {ruta}: {(int)r.StatusCode} {texto}");
        }

        Assert.Equal(huella, await CanvasE2E.HuellaSinBitacoraAsync()); // nada borrado: ningún vínculo huérfano
        var s = await ctx.SincronizarExitosaAsync(SinCambiosQa, ctx.RutaQa);
        Assert.DoesNotContain(CanvasE2E.Codigos(s, "errores"), x => x.StartsWith("VINCULO_INVALIDO", StringComparison.Ordinal));
    });

    // =================================================================================================
    // Logs E2E
    // =================================================================================================

    [Fact]
    public Task Logs_E2E_SinCorreosNiNumerosDeCuenta() => ConLimpiezaAsync(false, async ctx =>
    {
        await using var f = new CanvasE2EFactory(ctx.RutaQa);
        await ctx.SincronizarExitosaAsync(ctx.PrimeraQa, factory: f);
        var datos = Enumerable.Range(1, 15).SelectMany(i => new[] { $"estudiante{i:00}@demo.aulacheck.test", $"DEMO-{(i <= 10 ? i : 1000 + i - 10):0000}" })
            .Concat(new[] { "docente99@demo.aulacheck.test", InstantaneaQa.CuentaQa1, InstantaneaQa.CuentaQa2, "qac-0001@qa.aulacheck.test" }).ToList();
        Assert.All(f.Logs.Entradas, l => Assert.All(datos, d => Assert.DoesNotContain(d, l.TextoCompleto, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(f.Logs.Entradas, l => l.EventoId == 3004);
    });
}
