using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 4 (parte B), end to end contra AulaCheckDB: CRUD de asignaturas, estudiantes y matrículas.
/// REGLAS: los datos demo NO se modifican. Toda escritura usa datos TEMPORALES: asignaturas <c>QA-…</c> de la sección
/// <c>QA</c>, fichas <c>QA-…</c> / <c>[QA] …</c> / <c>@qa.aulacheck.test</c> y usuarios temporales [QA] (el
/// Administrador que escribe es un usuario temporal). Las asignaturas pueden asignarse a docente01/docente02 (no
/// modifica al docente). Cada prueba limpia en <c>finally</c> (matrículas → asignaturas/estudiantes → TokensRevocados
/// → usuarios) y el fixture verifica al final la huella de los datos no [QA].
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class GestionAcademicaE2ETests(AulaCheckDbE2EFixture fixture, ITestOutputHelper output)
{
    private const string Docente01 = "docente01@demo.aulacheck.test";
    private const string Docente02 = "docente02@demo.aulacheck.test";
    private const int Concurrencia = 10;

    private static string Sufijo() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static string Inv(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static async Task<int> DocenteIdAsync(string email)
        => (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT d.Id FROM academico.Docentes d JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId WHERE u.Email = @e", ("@e", email)))["Id"]!;

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient client, string metodo, string ruta, string? token, object? cuerpo = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cuerpo is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(cuerpo, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json");
        }

        return client.SendAsync(request);
    }

    private static async Task<(HttpStatusCode Codigo, JsonElement Json, HttpResponseMessage Respuesta)> PedirAsync(
        HttpClient client, string metodo, string ruta, string? token, object? cuerpo = null)
    {
        var r = await EnviarAsync(client, metodo, ruta, token, cuerpo);
        var texto = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selloSeguridad", texto, StringComparison.OrdinalIgnoreCase);
        JsonElement json = default;
        if (texto.Length > 0)
        {
            using var doc = JsonDocument.Parse(texto);
            json = doc.RootElement.Clone();
        }

        return (r.StatusCode, json, r);
    }

    /// <summary>Usuario Administrador TEMPORAL [QA] y su token.</summary>
    private async Task<(int Id, string Token)> AdminTemporalAsync(HttpClient client)
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Administrador);
        return (id, await Http.TokenAsync(client, email, password));
    }

    private static object NuevaAsignatura(string codigo, int docenteId, string? nombre = null, string periodo = "2026-III")
        => new { codigo, nombre = nombre ?? "[QA] " + codigo, seccion = "QA", periodo, docenteId };

    private static object NuevoEstudiante(string cuenta, string? nombre = null, string? email = null)
        => new { numeroCuenta = cuenta, nombreCompleto = nombre ?? "[QA] " + cuenta, emailInstitucional = email ?? $"{cuenta.ToLowerInvariant()}@qa.aulacheck.test" };

    private static async Task<int> CrearAsync(HttpClient client, string token, string ruta, object cuerpo)
    {
        var (codigo, json, r) = await PedirAsync(client, "POST", ruta, token, cuerpo);
        using var _ = r;
        Assert.True(codigo == HttpStatusCode.Created, $"POST {ruta}: {(int)codigo} {json}");
        return json.GetProperty("id").GetInt32();
    }

    private static async Task<int> ContarAsync(string sql, params (string, object)[] p)
        => Convert.ToInt32(Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(sql, p))["n"], CultureInfo.InvariantCulture);

    private static async Task LimpiarAsync(params int[] usuarios)
    {
        // Orden obligatorio: matrículas → asignaturas/estudiantes → TokensRevocados → usuarios. Si la limpieza
        // académica falla, se intentan igualmente los usuarios (que vuelven a pasar por la limpieza académica) y se
        // relanzan todos los errores.
        Exception? academica = null;
        try
        {
            await AulaCheckDbE2EFixture.BorrarAcademicosQaAsync();
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or TimeoutException)
        {
            academica = ex;
        }

        await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(usuarios);
        if (academica is not null)
        {
            throw academica;
        }

        Assert.Equal(0, await ContarAsync($"SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE {AulaCheckDbE2EFixture.FiltroAsignaturasQa}"));
        Assert.Equal(0, await ContarAsync($"SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE {AulaCheckDbE2EFixture.FiltroEstudiantesQa}"));
    }

    // =====================================================================================================
    // Flujo completo
    // =====================================================================================================

    [Fact]
    public async Task FlujoCompleto_Asignatura_Estudiante_Matricula_Retiro_Reactivacion_409_422_YDelete409()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var docente01 = await DocenteIdAsync(Docente01);

            // 1. Crear asignatura (201 + Location) y estudiante (201 + Location).
            var (ca, asignatura, ra) = await PedirAsync(client, "POST", "/api/asignaturas", admin, NuevaAsignatura($"QA-{s}", docente01, $"[QA] Flujo {s}"));
            using (ra)
            {
                Assert.Equal(HttpStatusCode.Created, ca);
                Assert.Equal($"/api/asignaturas/{asignatura.GetProperty("id").GetInt32()}", ra.Headers.Location!.AbsolutePath);
            }

            var asignaturaId = asignatura.GetProperty("id").GetInt32();
            Assert.Equal(docente01, asignatura.GetProperty("docente").GetProperty("id").GetInt32());
            Assert.StartsWith("[DEMO]", asignatura.GetProperty("docente").GetProperty("nombreCompleto").GetString(), StringComparison.Ordinal);
            var fila = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Codigo, Seccion, Periodo, DocenteId, Activa FROM academico.Asignaturas WHERE Id = @id", ("@id", asignaturaId)));
            Assert.Equal(($"QA-{s}", "QA", "2026-III", docente01, true), ((string)fila["Codigo"]!, (string)fila["Seccion"]!, (string)fila["Periodo"]!, (int)fila["DocenteId"]!, (bool)fila["Activa"]!));

            var (ce, estudiante, re) = await PedirAsync(client, "POST", "/api/estudiantes", admin, NuevoEstudiante($"QA-{s}", email: $"  QA-{s}@QA.AulaCheck.Test "));
            using (re)
            {
                Assert.Equal(HttpStatusCode.Created, ce);
                Assert.Equal($"/api/estudiantes/{estudiante.GetProperty("id").GetInt32()}", re.Headers.Location!.AbsolutePath);
            }

            var estudianteId = estudiante.GetProperty("id").GetInt32();
            Assert.Equal($"qa-{s.ToLowerInvariant()}@qa.aulacheck.test", estudiante.GetProperty("emailInstitucional").GetString());

            // 2. Matricular: 201 con Location al listado.
            var (cm, matricula, rm) = await PedirAsync(client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", admin, new { estudianteId });
            using (rm)
            {
                Assert.Equal(HttpStatusCode.Created, cm);
                Assert.Equal($"/api/asignaturas/{asignaturaId}/matriculas", rm.Headers.Location!.OriginalString);
            }

            Assert.Equal("Activa", matricula.GetProperty("estado").GetString());
            var fecha = matricula.GetProperty("fechaMatriculaUtc").GetString();
            Assert.EndsWith("Z", fecha, StringComparison.Ordinal);
            Assert.Equal("Activa", (string)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT Estado FROM academico.Matriculas WHERE AsignaturaId = @a AND EstudianteId = @e", ("@a", asignaturaId), ("@e", estudianteId)))["Estado"]!);

            // 3. Listar (detalle con estudiantesMatriculados y listado de matrículas).
            var (_, detalle, rd) = await PedirAsync(client, "GET", $"/api/asignaturas/{asignaturaId}", admin);
            rd.Dispose();
            Assert.Equal(1, detalle.GetProperty("estudiantesMatriculados").GetInt32());
            var (_, lista, rl) = await PedirAsync(client, "GET", $"/api/asignaturas/{asignaturaId}/matriculas", admin);
            rl.Dispose();
            Assert.Equal(estudianteId, Assert.Single(lista.EnumerateArray().ToList()).GetProperty("estudianteId").GetInt32());

            // 4. Retirar (PATCH) → 200; el contador baja; el filtro ?estado funciona.
            var (cr, retirada, rr) = await PedirAsync(client, "PATCH", $"/api/asignaturas/{asignaturaId}/matriculas/{estudianteId}", admin, new { estado = "Retirada" });
            rr.Dispose();
            Assert.Equal(HttpStatusCode.OK, cr);
            Assert.Equal("Retirada", retirada.GetProperty("estado").GetString());
            var (_, detalle2, rd2) = await PedirAsync(client, "GET", $"/api/asignaturas/{asignaturaId}", admin);
            rd2.Dispose();
            Assert.Equal(0, detalle2.GetProperty("estudiantesMatriculados").GetInt32());
            var (_, soloActivas, rsa) = await PedirAsync(client, "GET", $"/api/asignaturas/{asignaturaId}/matriculas?estado=Activa", admin);
            var (_, soloRetiradas, rsr) = await PedirAsync(client, "GET", $"/api/asignaturas/{asignaturaId}/matriculas?estado=Retirada", admin);
            rsa.Dispose();
            rsr.Dispose();
            Assert.Equal(0, soloActivas.GetArrayLength());
            Assert.Equal(1, soloRetiradas.GetArrayLength());

            // Repetir el retiro: 200 sin cambios.
            var (crr, _, rrr) = await PedirAsync(client, "PATCH", $"/api/asignaturas/{asignaturaId}/matriculas/{estudianteId}", admin, new { estado = "Retirada" });
            rrr.Dispose();
            Assert.Equal(HttpStatusCode.OK, crr);

            // 5. Reactivar con POST → 200 (no 201), sin Location, con la fecha original.
            var (cx, reactivada, rx) = await PedirAsync(client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", admin, new { estudianteId });
            using (rx)
            {
                Assert.Equal(HttpStatusCode.OK, cx);
                Assert.Null(rx.Headers.Location);
            }

            Assert.Equal("Activa", reactivada.GetProperty("estado").GetString());
            Assert.Equal(fecha, reactivada.GetProperty("fechaMatriculaUtc").GetString());
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE AsignaturaId = @a", ("@a", asignaturaId)));

            // 6. Matricular de nuevo estando Activa → 409.
            var (c409, p409, r409) = await PedirAsync(client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", admin, new { estudianteId });
            using (r409)
            {
                await Http.AssertProblemAsync(r409, HttpStatusCode.Conflict, "El estudiante ya tiene una matrícula activa en esta asignatura.");
            }

            // 7. Desactivar la asignatura → POST con la matrícula Activa: 422; retirar se permite; reactivar (POST y PATCH): 422.
            var (cd, desactivada, rdes) = await PedirAsync(client, "PATCH", $"/api/asignaturas/{asignaturaId}/estado", admin, new { activa = false });
            rdes.Dispose();
            Assert.Equal(HttpStatusCode.OK, cd);
            Assert.False(desactivada.GetProperty("activa").GetBoolean());

            using (var r = await EnviarAsync(client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", admin, new { estudianteId }))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.UnprocessableEntity, "La asignatura está inactiva y no admite matrículas.");
            }

            using (var r = await EnviarAsync(client, "PATCH", $"/api/asignaturas/{asignaturaId}/matriculas/{estudianteId}", admin, new { estado = "Retirada" }))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            using (var r = await EnviarAsync(client, "POST", $"/api/asignaturas/{asignaturaId}/matriculas", admin, new { estudianteId }))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.UnprocessableEntity, "La asignatura está inactiva y no admite matrículas.");
            }

            using (var r = await EnviarAsync(client, "PATCH", $"/api/asignaturas/{asignaturaId}/matriculas/{estudianteId}", admin, new { estado = "Activa" }))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.UnprocessableEntity, "La asignatura está inactiva y no admite matrículas.");
            }

            Assert.Equal("Retirada", (string)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT Estado FROM academico.Matriculas WHERE AsignaturaId = @a AND EstudianteId = @e", ("@a", asignaturaId), ("@e", estudianteId)))["Estado"]!);

            // 8. DELETE con matrículas (aunque estén retiradas) → 409 con detail que las enumera; también la ficha.
            using (var r = await EnviarAsync(client, "DELETE", $"/api/asignaturas/{asignaturaId}", admin))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, "No se puede eliminar la asignatura porque tiene matrículas. Desactívela en su lugar.");
            }

            using (var r = await EnviarAsync(client, "DELETE", $"/api/estudiantes/{estudianteId}", admin))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, "No se puede eliminar el estudiante porque tiene matrículas. Desactívelo en su lugar.");
            }

            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Id = @a", ("@a", asignaturaId)));
            _ = (c409, p409);
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Listados: paginación y búsqueda con comodines literales
    // =====================================================================================================

    [Fact]
    public async Task Listados_PaginacionYBusquedaConComodinesLiterales()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var docente01 = await DocenteIdAsync(Docente01);

            // Pares "literal" / "lo que encontraría el comodín": si % _ [ no se escaparan, aparecerían ambos.
            var nombres = new Dictionary<string, string>
            {
                ["QA-" + s + "-1"] = $"[QA] {s} 5%",
                ["QA-" + s + "-2"] = $"[QA] {s} 5x",
                ["QA-" + s + "-3"] = $"[QA] {s} a_b",
                ["QA-" + s + "-4"] = $"[QA] {s} acb",
                ["QA-" + s + "-5"] = $"[QA] {s} [z]",
                ["QA-" + s + "-6"] = $"[QA] {s} z",
                ["QA-" + s + "-7"] = $"[QA] {s} c:\\x",
            };
            foreach (var (cuenta, nombre) in nombres)
            {
                await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante(cuenta, nombre));
            }

            async Task<List<string>> BuscarEstudiantesAsync(string buscar)
            {
                var (c, json, r) = await PedirAsync(client, "GET", $"/api/estudiantes?tamano=100&buscar={Uri.EscapeDataString(buscar)}", admin);
                r.Dispose();
                Assert.Equal(HttpStatusCode.OK, c);
                return json.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("numeroCuenta").GetString()!).ToList();
            }

            Assert.Equal(["QA-" + s + "-1"], await BuscarEstudiantesAsync($"{s} 5%"));
            Assert.Equal(["QA-" + s + "-3"], await BuscarEstudiantesAsync($"{s} a_b"));
            Assert.Equal(["QA-" + s + "-5"], await BuscarEstudiantesAsync($"{s} [z]"));
            Assert.Equal(["QA-" + s + "-7"], await BuscarEstudiantesAsync($"{s} c:\\x"));
            Assert.Equal(7, (await BuscarEstudiantesAsync($"  {s.ToLowerInvariant()}  ")).Count);    // sin distinguir mayúsculas y recortado
            Assert.Equal(["QA-" + s + "-1"], await BuscarEstudiantesAsync($"{s.ToLowerInvariant()}-1@qa.aulacheck")); // por correo
            Assert.Equal(["QA-" + s + "-2"], await BuscarEstudiantesAsync("QA-" + s + "-2"));            // por número de cuenta
            Assert.Empty(await BuscarEstudiantesAsync($"{s} %"));

            // Paginación: orden por número de cuenta, total real y página posterior a la última.
            var vistos = new List<string>();
            for (var pagina = 1; pagina <= 4; pagina++)
            {
                var (c, json, r) = await PedirAsync(client, "GET", $"/api/estudiantes?buscar={s}&tamano=2&pagina={pagina}", admin);
                r.Dispose();
                Assert.Equal(HttpStatusCode.OK, c);
                Assert.Equal(7, json.GetProperty("total").GetInt32());
                Assert.Equal(pagina, json.GetProperty("pagina").GetInt32());
                Assert.Equal(2, json.GetProperty("tamano").GetInt32());
                vistos.AddRange(json.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("numeroCuenta").GetString()!));
            }

            Assert.Equal(nombres.Keys.Order(StringComparer.Ordinal), vistos);
            var (_, fuera, rf) = await PedirAsync(client, "GET", $"/api/estudiantes?buscar={s}&tamano=2&pagina=5", admin);
            rf.Dispose();
            Assert.Equal(0, fuera.GetProperty("items").GetArrayLength());
            Assert.Equal(7, fuera.GetProperty("total").GetInt32());

            // Asignaturas: búsqueda literal por nombre y por código, filtros de periodo y estado.
            var a1 = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-A", docente01, $"[QA] {s} 100%"));
            await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-B", docente01, $"[QA] {s} 1000"));
            await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}_C", docente01, $"[QA] {s} otra", periodo: "2027-I"));
            using (var r = await EnviarAsync(client, "PATCH", $"/api/asignaturas/{a1}/estado", admin, new { activa = false }))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            async Task<List<string>> BuscarAsignaturasAsync(string consulta)
            {
                var (c, json, r) = await PedirAsync(client, "GET", $"/api/asignaturas?tamano=100&{consulta}", admin);
                r.Dispose();
                Assert.Equal(HttpStatusCode.OK, c);
                return json.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("codigo").GetString()!).ToList();
            }

            Assert.Equal([$"QA-{s}-A"], await BuscarAsignaturasAsync("buscar=" + Uri.EscapeDataString($"{s} 100%")));
            Assert.Equal([$"QA-{s}_C"], await BuscarAsignaturasAsync("buscar=" + Uri.EscapeDataString($"QA-{s}_")));
            Assert.Equal([$"QA-{s}_C"], await BuscarAsignaturasAsync($"buscar={s}&periodo=2027-I"));
            // El orden es el de la intercalación de la base (Modern_Spanish_CI_AS ordena "_C" antes que "-B").
            var activas = await BuscarAsignaturasAsync($"buscar={s}&activa=true");
            var ordenBase = (await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT Codigo FROM academico.Asignaturas WHERE Codigo IN (@b, @c) ORDER BY Codigo, Seccion, Periodo, Id", ("@b", $"QA-{s}-B"), ("@c", $"QA-{s}_C")))
                .Select(f => (string)f["Codigo"]!).ToList();
            Assert.Equal(ordenBase, activas);
            Assert.Equal([$"QA-{s}-A"], await BuscarAsignaturasAsync($"buscar={s}&activa=false"));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Duplicados
    // =====================================================================================================

    [Fact]
    public async Task Duplicados_409_EnPostYPut_YLaBaseConservaUnaSolaFila()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var docente01 = await DocenteIdAsync(Docente01);
            var docente02 = await DocenteIdAsync(Docente02);
            var x = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-X", docente01));
            var y = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-Y", docente02));

            // Asignatura: código + sección + periodo (también con otra grafía: la intercalación no distingue mayúsculas).
            foreach (var codigo in new[] { $"QA-{s}-X", $"qa-{s.ToLowerInvariant()}-x", $"  QA-{s}-X  " })
            {
                using var r = await EnviarAsync(client, "POST", "/api/asignaturas", admin, NuevaAsignatura(codigo, docente02));
                var p = await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, null);
                Assert.StartsWith("Ya existe una asignatura con el código", p.GetProperty("detail").GetString(), StringComparison.Ordinal);
            }

            // PUT de Y con los datos de X → 409 y Y no cambia.
            using (var r = await EnviarAsync(client, "PUT", $"/api/asignaturas/{y}", admin, NuevaAsignatura($"QA-{s}-X", docente02)))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe una asignatura con el código 'QA-{s}-X', la sección 'QA' y el periodo '2026-III'.");
            }

            Assert.Equal($"QA-{s}-Y", (string)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Codigo FROM academico.Asignaturas WHERE Id = @id", ("@id", y)))["Codigo"]!);
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Codigo = @c", ("@c", $"QA-{s}-X")));

            // PUT con sus mismos datos → 200; con otro periodo → 200 (no es duplicado).
            using (var r = await EnviarAsync(client, "PUT", $"/api/asignaturas/{x}", admin, NuevaAsignatura($"QA-{s}-X", docente01, "[QA] Renombrada")))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            using (var r = await EnviarAsync(client, "PUT", $"/api/asignaturas/{y}", admin, NuevaAsignatura($"QA-{s}-X", docente02, periodo: "2027-I")))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            // Docente inexistente → 422 (antes que el 409).
            using (var r = await EnviarAsync(client, "POST", "/api/asignaturas", admin, NuevaAsignatura($"QA-{s}-X", int.MaxValue)))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.UnprocessableEntity, "El docente indicado no existe.");
            }

            // Estudiantes: número de cuenta y correo.
            var e1 = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante($"QA-{s}-1"));
            var e2 = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante($"QA-{s}-2"));
            using (var r = await EnviarAsync(client, "POST", "/api/estudiantes", admin, NuevoEstudiante($"QA-{s}-1", email: $"otro-{s}@qa.aulacheck.test")))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe un estudiante con el número de cuenta 'QA-{s}-1'.");
            }

            using (var r = await EnviarAsync(client, "POST", "/api/estudiantes", admin, NuevoEstudiante($"qa-{s.ToLowerInvariant()}-1", email: $"otro2-{s}@qa.aulacheck.test")))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe un estudiante con el número de cuenta 'qa-{s.ToLowerInvariant()}-1'.");
            }

            using (var r = await EnviarAsync(client, "POST", "/api/estudiantes", admin, NuevoEstudiante($"QA-{s}-3", email: $"QA-{s}-1@QA.AULACHECK.TEST")))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe un estudiante con el correo institucional 'qa-{s.ToLowerInvariant()}-1@qa.aulacheck.test'.");
            }

            using (var r = await EnviarAsync(client, "PUT", $"/api/estudiantes/{e2}", admin, NuevoEstudiante($"QA-{s}-1", email: $"qa-{s.ToLowerInvariant()}-2@qa.aulacheck.test")))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe un estudiante con el número de cuenta 'QA-{s}-1'.");
            }

            using (var r = await EnviarAsync(client, "PUT", $"/api/estudiantes/{e2}", admin, NuevoEstudiante($"QA-{s}-2", email: $"qa-{s.ToLowerInvariant()}-1@qa.aulacheck.test")))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, $"Ya existe un estudiante con el correo institucional 'qa-{s.ToLowerInvariant()}-1@qa.aulacheck.test'.");
            }

            Assert.Equal($"QA-{s}-2", (string)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT NumeroCuenta FROM academico.Estudiantes WHERE Id = @id", ("@id", e2)))["NumeroCuenta"]!);
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta = @c", ("@c", $"QA-{s}-1")));
            _ = e1;
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Docente: solo sus asignaturas
    // =====================================================================================================

    [Fact]
    public async Task Docente_VeSoloSusAsignaturas_LaAjenaEs404EnDetalleYMatriculas_YNoPuedeEscribir()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var docente01 = await DocenteIdAsync(Docente01);
            var docente02 = await DocenteIdAsync(Docente02);
            var propia = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-D1", docente01));
            var ajena = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}-D2", docente02));
            var est = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante($"QA-{s}"));
            foreach (var a in new[] { propia, ajena })
            {
                using var r = await EnviarAsync(client, "POST", $"/api/asignaturas/{a}/matriculas", admin, new { estudianteId = est });
                Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            }

            // Solo logins correctos y lecturas con los docentes demo.
            var token01 = await Http.TokenAsync(client, Docente01, DemoDataSeeder.DemoPassword);
            var token02 = await Http.TokenAsync(client, Docente02, DemoDataSeeder.DemoPassword);

            foreach (var (token, mia, otra, docenteId) in new[] { (token01, propia, ajena, docente01), (token02, ajena, propia, docente02) })
            {
                var (c, lista, rl) = await PedirAsync(client, "GET", "/api/asignaturas?tamano=100", token);
                rl.Dispose();
                Assert.Equal(HttpStatusCode.OK, c);
                var items = lista.GetProperty("items").EnumerateArray().ToList();
                Assert.All(items, i => Assert.Equal(docenteId, i.GetProperty("docente").GetProperty("id").GetInt32()));
                Assert.Contains(items, i => i.GetProperty("id").GetInt32() == mia);
                Assert.DoesNotContain(items, i => i.GetProperty("id").GetInt32() == otra);
                Assert.Equal(
                    await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE DocenteId = @d", ("@d", docenteId)),
                    lista.GetProperty("total").GetInt32());

                using (var r = await EnviarAsync(client, "GET", $"/api/asignaturas/{mia}", token))
                {
                    Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                }

                using (var r = await EnviarAsync(client, "GET", $"/api/asignaturas/{mia}/matriculas", token))
                {
                    Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                    Assert.Equal(est, Assert.Single((await Http.JsonAsync(r)).EnumerateArray().ToList()).GetProperty("estudianteId").GetInt32());
                }

                using (var r = await EnviarAsync(client, "GET", $"/api/asignaturas/{otra}", token))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.NotFound, "La asignatura no existe.");
                }

                using (var r = await EnviarAsync(client, "GET", $"/api/asignaturas/{otra}/matriculas", token))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.NotFound, "La asignatura no existe.");
                }

                // Escribir, ni siquiera en la suya: 403.
                using (var r = await EnviarAsync(client, "PATCH", $"/api/asignaturas/{mia}/estado", token, new { activa = false }))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.Forbidden, Http.DetalleProhibido);
                }

                using (var r = await EnviarAsync(client, "GET", "/api/estudiantes", token))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.Forbidden, Http.DetalleProhibido);
                }
            }

            Assert.Equal(2, await ContarAsync($"SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE {AulaCheckDbE2EFixture.FiltroAsignaturasQa} AND Activa = 1 AND Codigo LIKE @c", ("@c", $"QA-{s}-%")));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    [Fact]
    public async Task Docentes_ListaReal_OrdenadaYSinDatosSensibles()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            using var r = await EnviarAsync(client, "GET", "/api/docentes", admin);
            var texto = await r.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sello", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("AQAAAAE", texto, StringComparison.Ordinal); // prefijo Base64 de un hash Identity V3
            var esperados = await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT d.Id, u.Email FROM academico.Docentes d JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId ORDER BY u.NombreCompleto, d.Id");
            var lista = (await Http.JsonAsync(r)).EnumerateArray().ToList();
            Assert.Equal(esperados.Select(e => (int)e["Id"]!), lista.Select(d => d.GetProperty("id").GetInt32()));
            Assert.Equal(esperados.Select(e => (string)e["Email"]!), lista.Select(d => d.GetProperty("email").GetString()!));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Desactivar un estudiante con usuario vinculado
    // =====================================================================================================

    [Fact]
    public async Task DesactivarEstudianteConUsuarioVinculado_SuTokenDa401EnTodo_EnUnaSolaTransaccion_YAlReactivarVuelveAServir()
    {
        await using var trazas = new E2ETraceApiFactory();
        using var client = trazas.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        var (usuarioId, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            var s = Sufijo();
            var estudianteId = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante($"QA-{s}"));
            await AulaCheckDbE2EFixture.VincularUsuarioQaAsync(estudianteId, usuarioId);
            var token = await Http.TokenAsync(client, email, password);

            (string Metodo, string Ruta, HttpStatusCode Antes)[] protegidos =
            [
                ("GET", "/api/auth/me", HttpStatusCode.OK),
                ("GET", "/api/estudiantes/me/matriculas", HttpStatusCode.OK),
                ("GET", "/api/usuarios", HttpStatusCode.Forbidden),
                ("GET", "/api/docentes/me/asignaturas", HttpStatusCode.Forbidden),
                ("GET", "/api/docentes", HttpStatusCode.Forbidden),
                ("GET", "/api/asignaturas", HttpStatusCode.Forbidden),
                ("GET", "/api/asignaturas/1", HttpStatusCode.Forbidden),
                ("GET", "/api/estudiantes", HttpStatusCode.Forbidden),
                ("GET", $"/api/estudiantes/{estudianteId}", HttpStatusCode.Forbidden),
            ];
            foreach (var (metodo, ruta, antes) in protegidos)
            {
                using var r = await EnviarAsync(client, metodo, ruta, token);
                Assert.True(antes == r.StatusCode, $"{ruta} antes de desactivar: {(int)r.StatusCode}");
            }

            using (var me = await EnviarAsync(client, "GET", "/api/auth/me", token))
            {
                Assert.Equal(estudianteId, (await Http.JsonAsync(me)).GetProperty("estudiante").GetProperty("id").GetInt32());
            }

            // Desactivar la ficha (Administrador).
            var previos = trazas.Logs.Entradas.Count;
            var (cd, desactivado, rd) = await PedirAsync(client, "PATCH", $"/api/estudiantes/{estudianteId}/estado", admin, new { activo = false });
            rd.Dispose();
            var durante = trazas.Logs.Entradas.Skip(previos).ToList();
            Assert.Equal(HttpStatusCode.OK, cd);
            Assert.False(desactivado.GetProperty("activo").GetBoolean());
            Assert.Equal(usuarioId, desactivado.GetProperty("usuarioId").GetInt32());

            // En la base cambiaron ambos.
            var estado = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT e.Activo AS EA, u.Activo AS UA FROM academico.Estudiantes e JOIN seguridad.Usuarios u ON u.Id = e.UsuarioId WHERE e.Id = @e", ("@e", estudianteId)));
            Assert.False((bool)estado["EA"]!);
            Assert.False((bool)estado["UA"]!);

            // Misma operación: un único SaveChanges = una transacción que contiene los dos UPDATE.
            DocumentarTransaccion(durante, out var iniciadas, out var confirmadas, out var updateEstudiante, out var updateUsuario, out var enTransaccion);
            Assert.Equal(1, iniciadas);
            Assert.Equal(1, confirmadas);
            Assert.True(updateEstudiante && updateUsuario, "Faltan los UPDATE de Estudiantes y Usuarios en los logs de EF.");
            Assert.True(enTransaccion, "Los dos UPDATE no están entre el inicio y la confirmación de la misma transacción.");

            // El token del usuario vinculado da 401 inmediatamente en TODOS los endpoints protegidos.
            foreach (var (metodo, ruta, _) in protegidos.Append(("POST", "/api/auth/logout", HttpStatusCode.NoContent)).Append(("POST", "/api/auth/logout-all", HttpStatusCode.NoContent)))
            {
                using var r = await EnviarAsync(client, metodo, ruta, token);
                await Http.AssertNoAutenticadoAsync(r);
            }

            // Y no puede iniciar sesión (usuario inactivo).
            using (var login = await Http.LoginAsync(client, email, password))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
            }

            // Reactivar la ficha: ambos vuelven a Activo=1 y el MISMO token vuelve a funcionar.
            using (var r = await EnviarAsync(client, "PATCH", $"/api/estudiantes/{estudianteId}/estado", admin, new { activo = true }))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            estado = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT e.Activo AS EA, u.Activo AS UA FROM academico.Estudiantes e JOIN seguridad.Usuarios u ON u.Id = e.UsuarioId WHERE e.Id = @e", ("@e", estudianteId)));
            Assert.True((bool)estado["EA"]!);
            Assert.True((bool)estado["UA"]!);
            foreach (var (metodo, ruta, antes) in protegidos)
            {
                using var r = await EnviarAsync(client, metodo, ruta, token);
                Assert.True(antes == r.StatusCode, $"{ruta} tras reactivar: {(int)r.StatusCode}");
            }

            // Una ficha con usuario vinculado no se borra: 409.
            using (var r = await EnviarAsync(client, "DELETE", $"/api/estudiantes/{estudianteId}", admin))
            {
                await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, "No se puede eliminar el estudiante porque tiene un usuario vinculado. Desactívelo en su lugar.");
            }

            // Ninguna entrada de log (de ningún nivel) contiene el token.
            Assert.DoesNotContain(trazas.Logs.Entradas, e => e.TextoCompleto.Contains(token, StringComparison.Ordinal));
        }
        finally
        {
            await LimpiarAsync(usuarioId, adminId);
        }
    }

    private void DocumentarTransaccion(
        List<CapturaDeLogs.EntradaLog> entradas,
        out int iniciadas,
        out int confirmadas,
        out bool updateEstudiante,
        out bool updateUsuario,
        out bool enTransaccion)
    {
        var relevantes = entradas
            .Select((e, i) => (e, i))
            .Where(x => x.e.Categoria is "Microsoft.EntityFrameworkCore.Database.Transaction" or "Microsoft.EntityFrameworkCore.Database.Command")
            .ToList();
        foreach (var (e, _) in relevantes)
        {
            output.WriteLine($"  [{e.Nivel}] {e.Categoria} ({e.EventoId}): {e.Mensaje.Replace(Environment.NewLine, " ", StringComparison.Ordinal)}");
        }

        // RelationalEventId: 20200 TransactionStarted, 20202 TransactionCommitted, 20101 CommandExecuted.
        var inicio = relevantes.Where(x => x.e.EventoId == 20200).Select(x => x.i).DefaultIfEmpty(-1).First();
        var fin = relevantes.Where(x => x.e.EventoId == 20202).Select(x => x.i).DefaultIfEmpty(-1).First();
        iniciadas = relevantes.Count(x => x.e.EventoId == 20200);
        confirmadas = relevantes.Count(x => x.e.EventoId == 20202);
        var ejecutados = relevantes.Where(x => x.e.EventoId == 20101).ToList();
        var ue = ejecutados.Where(x => x.e.Mensaje.Contains("UPDATE [academico].[Estudiantes]", StringComparison.Ordinal)).Select(x => x.i).ToList();
        var uu = ejecutados.Where(x => x.e.Mensaje.Contains("UPDATE [seguridad].[Usuarios]", StringComparison.Ordinal)).Select(x => x.i).ToList();
        updateEstudiante = ue.Count == 1;
        updateUsuario = uu.Count == 1;
        enTransaccion = inicio >= 0 && fin > inicio && ue.All(i => i > inicio && i < fin) && uu.All(i => i > inicio && i < fin);
    }

    // =====================================================================================================
    // DELETE físico sin dependencias
    // =====================================================================================================

    [Fact]
    public async Task DeleteSinDependencias_204_YDesapareceDeLaBase_YLuego404()
    {
        using var client = fixture.Factory.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var a = await CrearAsync(client, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}", await DocenteIdAsync(Docente02)));
            var e = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante($"QA-{s}"));

            foreach (var ruta in new[] { $"/api/asignaturas/{a}", $"/api/estudiantes/{e}" })
            {
                using (var r = await EnviarAsync(client, "DELETE", ruta, admin))
                {
                    Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
                    Assert.Empty(await r.Content.ReadAsByteArrayAsync());
                }

                using (var r = await EnviarAsync(client, "GET", ruta, admin))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.NotFound, null);
                }

                using (var r = await EnviarAsync(client, "DELETE", ruta, admin))
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.NotFound, null);
                }
            }

            Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Id = @id", ("@id", a)));
            Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE Id = @id", ("@id", e)));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Concurrencia y logs
    // =====================================================================================================

    /// <summary>Ejecuta <paramref name="n"/> operaciones a la vez (todas esperan la misma señal de salida).</summary>
    private static async Task<T[]> SimultaneasAsync<T>(int n, Func<int, Task<T>> operacion)
    {
        var salida = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = Enumerable.Range(0, n).Select(i => Task.Run(async () =>
        {
            await salida.Task;
            return await operacion(i);
        })).ToArray();
        salida.SetResult();
        return await Task.WhenAll(tareas);
    }

    /// <summary>
    /// Escribe en la salida de la prueba un resumen EXACTO (categoría, EventId, nivel y número de entradas) de los
    /// logs de la ráfaga, y el texto completo de las entradas de nivel Warning o superior. Devuelve las de nivel
    /// Error o superior que contienen alguno de los valores sensibles.
    /// </summary>
    private List<CapturaDeLogs.EntradaLog> AnalizarLogs(string titulo, List<CapturaDeLogs.EntradaLog> rafaga, params string[] valoresSensibles)
    {
        output.WriteLine($"== {titulo}: {rafaga.Count} entradas de log durante la ráfaga ==");
        foreach (var g in rafaga.GroupBy(e => (e.Categoria, e.EventoId, e.EventoNombre, e.Nivel)).OrderBy(g => g.Key.Categoria, StringComparer.Ordinal).ThenBy(g => g.Key.EventoId))
        {
            var conValor = g.Where(e => valoresSensibles.Any(v => e.TextoCompleto.Contains(v, StringComparison.OrdinalIgnoreCase))).ToList();
            output.WriteLine($"  {g.Key.Nivel,-11} {g.Key.Categoria} EventId={g.Key.EventoId} ({g.Key.EventoNombre}): {g.Count()} (con el valor duplicado: {conValor.Count})");
            if (conValor.Count > 0)
            {
                var texto = conValor[0].TextoCompleto.Replace(Environment.NewLine, " ¶ ", StringComparison.Ordinal);
                output.WriteLine($"      ejemplo: {texto[..Math.Min(texto.Length, 900)]}");
            }
        }

        output.WriteLine($"  Entradas de nivel Warning o superior: {rafaga.Count(e => e.Nivel >= LogLevel.Warning)}; de nivel Error o superior: {rafaga.Count(e => e.Nivel >= LogLevel.Error)}; " +
            $"RelationalEventId.CommandError (20102): {rafaga.Count(e => e.EventoId == 20102)}.");

        foreach (var e in rafaga.Where(e => e.Nivel >= LogLevel.Warning))
        {
            output.WriteLine($"  >> [{e.Nivel}] {e.Categoria} ({e.EventoId}): {e.TextoCompleto.Replace(Environment.NewLine, " ¶ ", StringComparison.Ordinal)}");
        }

        return rafaga
            .Where(e => e.Nivel >= LogLevel.Error && valoresSensibles.Any(v => e.TextoCompleto.Contains(v, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    [Fact]
    public async Task Concurrencia_DiezAltasDelMismoEstudiante_Un201_Resto409_Ningun500_UnaFila_YSinErroresConElValor()
    {
        await using var trazas = new E2ETraceApiFactory();
        using var adminClient = trazas.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(adminClient);
        try
        {
            var s = Sufijo();
            var cuenta = $"QA-{s}";
            var correo = $"qa-{s.ToLowerInvariant()}@qa.aulacheck.test";
            var previos = trazas.Logs.Entradas.Count;

            var codigos = await SimultaneasAsync(Concurrencia, async _ =>
            {
                using var client = trazas.CreateClient();
                using var r = await EnviarAsync(client, "POST", "/api/estudiantes", admin, NuevoEstudiante(cuenta, email: correo));
                if (r.StatusCode == HttpStatusCode.Conflict)
                {
                    await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, null);
                }

                return r.StatusCode;
            });

            var rafaga = trazas.Logs.Entradas.Skip(previos).ToList();
            output.WriteLine("Códigos: " + string.Join(", ", codigos.Select(c => (int)c)));
            Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
            Assert.Equal(Concurrencia - 1, codigos.Count(c => c == HttpStatusCode.Conflict));
            Assert.DoesNotContain(codigos, c => (int)c >= 500);
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta = @c", ("@c", cuenta)));

            var filtraciones = AnalizarLogs("Altas simultáneas de estudiante", rafaga, cuenta, correo);
            Assert.True(
                filtraciones.Count == 0,
                $"{filtraciones.Count} entradas de nivel Error o superior contienen el número de cuenta o el correo: " +
                string.Join(" | ", filtraciones.Select(f => $"{f.Categoria}({f.EventoId},{f.Nivel})").Distinct()));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    [Fact]
    public async Task Concurrencia_DiezMatriculasDelMismoPar_Un201_Resto409o200_Ningun500_UnaFila_YSinErroresConElValor()
    {
        await using var trazas = new E2ETraceApiFactory();
        using var adminClient = trazas.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(adminClient);
        try
        {
            var s = Sufijo();
            var a = await CrearAsync(adminClient, admin, "/api/asignaturas", NuevaAsignatura($"QA-{s}", await DocenteIdAsync(Docente01)));
            var cuenta = $"QA-{s}";
            var correo = $"qa-{s.ToLowerInvariant()}@qa.aulacheck.test";
            var e = await CrearAsync(adminClient, admin, "/api/estudiantes", NuevoEstudiante(cuenta, email: correo));
            var previos = trazas.Logs.Entradas.Count;

            var codigos = await SimultaneasAsync(Concurrencia, async _ =>
            {
                using var client = trazas.CreateClient();
                using var r = await EnviarAsync(client, "POST", $"/api/asignaturas/{a}/matriculas", admin, new { estudianteId = e });
                return r.StatusCode;
            });

            var rafaga = trazas.Logs.Entradas.Skip(previos).ToList();
            output.WriteLine("Códigos: " + string.Join(", ", codigos.Select(c => (int)c)));
            Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
            Assert.All(codigos, c => Assert.True(c is HttpStatusCode.Created or HttpStatusCode.Conflict or HttpStatusCode.OK, $"Código inesperado: {(int)c}"));
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas WHERE AsignaturaId = @a AND EstudianteId = @e", ("@a", a), ("@e", e)));

            var filtraciones = AnalizarLogs("Matrículas simultáneas del mismo par", rafaga, cuenta, correo, $"({Inv(a)}, {Inv(e)})");
            Assert.True(
                filtraciones.Count == 0,
                $"{filtraciones.Count} entradas de nivel Error o superior contienen datos de la matrícula duplicada: " +
                string.Join(" | ", filtraciones.Select(f => $"{f.Categoria}({f.EventoId},{f.Nivel})").Distinct()));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    [Fact]
    public async Task Concurrencia_DiezAltasDeLaMismaAsignatura_Un201_Resto409_Ningun500_UnaFila()
    {
        await using var trazas = new E2ETraceApiFactory();
        using var adminClient = trazas.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(adminClient);
        try
        {
            var s = Sufijo();
            var docente = await DocenteIdAsync(Docente02);
            var previos = trazas.Logs.Entradas.Count;

            var codigos = await SimultaneasAsync(Concurrencia, async _ =>
            {
                using var client = trazas.CreateClient();
                using var r = await EnviarAsync(client, "POST", "/api/asignaturas", admin, NuevaAsignatura($"QA-{s}", docente));
                return r.StatusCode;
            });

            output.WriteLine("Códigos: " + string.Join(", ", codigos.Select(c => (int)c)));
            Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
            Assert.Equal(Concurrencia - 1, codigos.Count(c => c == HttpStatusCode.Conflict));
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Codigo = @c", ("@c", $"QA-{s}")));
            var filtraciones = AnalizarLogs("Altas simultáneas de asignatura", trazas.Logs.Entradas.Skip(previos).ToList(), $"QA-{s}");
            output.WriteLine($"Entradas Error+ con el código duplicado: {filtraciones.Count}");
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    /// <summary>
    /// Regresión D-05 con TODOS los niveles de log (Trace): 16 logouts simultáneos con el mismo token → 0 entradas de
    /// nivel Error y el jti no aparece en ninguna entrada (tampoco en Debug/Trace).
    /// </summary>
    [Fact]
    public async Task D05_LogoutsSimultaneos_ConLogsTrace_CeroErrores_YElJtiNoApareceEnNingunNivel()
    {
        await using var trazas = new E2ETraceApiFactory();
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            string token;
            using (var login = trazas.CreateClient())
            {
                token = await Http.TokenAsync(login, email, password);
            }

            var jti = TokensDePrueba.LeerPayload(token).GetProperty("jti").GetString()!;
            var previos = trazas.Logs.Entradas.Count;
            var codigos = await SimultaneasAsync(16, async _ =>
            {
                using var client = trazas.CreateClient();
                using var r = await EnviarAsync(client, "POST", "/api/auth/logout", token);
                return r.StatusCode;
            });

            var rafaga = trazas.Logs.Entradas.Skip(previos).ToList();
            AnalizarLogs("16 logouts simultáneos (D-05)", rafaga, jti);
            Assert.All(codigos, c => Assert.True(c is HttpStatusCode.NoContent or HttpStatusCode.Unauthorized, $"Código inesperado: {(int)c}"));
            Assert.DoesNotContain(rafaga, e => e.Nivel >= LogLevel.Error);
            Assert.DoesNotContain(rafaga, e => e.TextoCompleto.Contains(jti, StringComparison.Ordinal));
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM seguridad.TokensRevocados WHERE Jti = @j", ("@j", jti)));
        }
        finally
        {
            await LimpiarAsync(id);
        }
    }

    /// <summary>
    /// Regresión D-B1 contra AulaCheckDB con logs Trace: crear y editar un estudiante (y la carrera de duplicados, que
    /// pasa por SaveChangesFailed) no deja el número de cuenta, el nombre ni el correo en claro en ningún log de nivel
    /// Information o superior, ni en el evento 102 de MVC (Trace). El único registro con valores es SaveChangesFailed
    /// (Debug), por diseño (observación O-B1).
    /// </summary>
    [Fact]
    public async Task DB1_CrearYEditarEstudiante_ConLogsTrace_SinDatosPersonalesEnClaro()
    {
        await using var trazas = new E2ETraceApiFactory();
        using var client = trazas.CreateClient();
        var (adminId, admin) = await AdminTemporalAsync(client);
        try
        {
            var s = Sufijo();
            var cuenta = $"QA-{s}";
            var nombre = $"[QA] Trazable {s}";
            var correo = $"trazable-{s.ToLowerInvariant()}@qa.aulacheck.test";
            var cuenta2 = $"QA-{s}-E";
            var nombre2 = $"[QA] Editado {s}";
            var correo2 = $"editado-{s.ToLowerInvariant()}@qa.aulacheck.test";
            var previos = trazas.Logs.Entradas.Count;

            var id = await CrearAsync(client, admin, "/api/estudiantes", NuevoEstudiante(cuenta, nombre, correo));
            using (var r = await EnviarAsync(client, "PUT", $"/api/estudiantes/{id}", admin, NuevoEstudiante(cuenta2, nombre2, correo2)))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            using (var r = await EnviarAsync(client, "GET", $"/api/estudiantes/{id}", admin))
            {
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            // Carrera: 5 altas simultáneas con los datos ya usados (pasan por la restricción única o por la comprobación previa).
            var codigos = await SimultaneasAsync(5, async _ =>
            {
                using var c = trazas.CreateClient();
                using var r = await EnviarAsync(c, "POST", "/api/estudiantes", admin, NuevoEstudiante($"QA-{s}-R", $"[QA] Carrera {s}", $"carrera-{s.ToLowerInvariant()}@qa.aulacheck.test"));
                return r.StatusCode;
            });
            Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));

            var rafaga = trazas.Logs.Entradas.Skip(previos).ToList();
            var sensibles = new[] { cuenta, nombre, correo, cuenta2, nombre2, correo2, $"QA-{s}-R", $"[QA] Carrera {s}", $"carrera-{s.ToLowerInvariant()}" };
            AnalizarLogs("D-B1: crear/editar estudiante con Trace", rafaga, sensibles);

            Assert.Contains(rafaga, e => e.EventoId == 102 && e.TextoCompleto.Contains("EstudianteRequest {", StringComparison.Ordinal));
            var filtraciones = rafaga
                .Where(e => !(e.Categoria == "Microsoft.EntityFrameworkCore.Update" && e.EventoId == 10000 && e.Nivel == LogLevel.Debug))
                .Where(e => sensibles.Any(v => e.TextoCompleto.Contains(v, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            Assert.True(
                filtraciones.Count == 0,
                $"{filtraciones.Count} entradas con datos personales en claro: " +
                string.Join(" | ", filtraciones.Select(f => $"{f.Categoria}({f.EventoId},{f.Nivel})").Distinct()));
        }
        finally
        {
            await LimpiarAsync(adminId);
        }
    }

    // =====================================================================================================
    // Integridad
    // =====================================================================================================

    [Fact]
    public async Task NoQuedanDatosAcademicosQa_YLosDemoNoCambiaron()
    {
        Assert.Equal(0, await ContarAsync($"SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE {AulaCheckDbE2EFixture.FiltroAsignaturasQa}"));
        Assert.Equal(0, await ContarAsync($"SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE {AulaCheckDbE2EFixture.FiltroEstudiantesQa}"));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Estudiantes WHERE NumeroCuenta LIKE N'QA-%' OR EmailInstitucional LIKE N'%@qa.aulacheck.test'"));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asignaturas WHERE Codigo LIKE N'QA-%' OR Seccion = N'QA'"));
        Assert.Equal(fixture.HuellaAcademicaNoQaInicial, await AulaCheckDbE2EFixture.LeerHuellaAcademicaNoQaAsync());
    }
}
