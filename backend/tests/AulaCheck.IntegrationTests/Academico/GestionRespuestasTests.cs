using System.Net;
using System.Text.Json;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// Respuestas de la Fase 4 (parte B) con datos EN MEMORIA: 201 con Location, formato exacto de los DTO,
/// ProblemDetails de 404/409/422 con <c>detail</c> en español, rutas <c>me</c> frente a <c>{id:int}</c>, ausencia de
/// datos sensibles y alcance del Docente.
/// </summary>
public sealed class GestionRespuestasTests(FakeApiFactory factory) : IClassFixture<FakeApiFactory>
{
    private static readonly string Admin = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);
    private static readonly string Docente = TokensDePrueba.Crear("Docente", DatosFalsos.DocenteId);

    private static string Sufijo() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<(HttpResponseMessage Respuesta, string Texto)> Enviar(string metodo, string ruta, string? json = null, string? token = null)
    {
        using var client = factory.CreateClient();
        var r = await GestionHttp.EnviarAsync(client, metodo, ruta, token ?? Admin, json);
        var texto = await r.Content.ReadAsStringAsync();
        GestionHttp.AssertSinDatosSensibles(texto, factory.Datos);
        return (r, texto);
    }

    private static JsonElement Parse(string texto)
    {
        using var doc = JsonDocument.Parse(texto);
        return doc.RootElement.Clone();
    }

    // ---------- 201 + Location ----------

    [Fact]
    public async Task PostAsignatura_201_LocationYDtoExacto()
    {
        var s = Sufijo();
        var (r, texto) = await Enviar("POST", "/api/asignaturas", GestionHttp.Json(new { codigo = $"  QA-{s} ", nombre = " [QA] Nueva ", seccion = " QA ", periodo = " 2026-III ", docenteId = GestionAcademicaFalsa.DocentePropioId }));
        using var _ = r;

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var json = Parse(texto);
        var id = json.GetProperty("id").GetInt32();
        Assert.Equal($"/api/asignaturas/{id}", r.Headers.Location!.AbsolutePath);
        // Fase 6: AsignaturaDto agrega los parámetros de asistencia predeterminados (cambio aditivo).
        Assert.Equal(["activa", "codigo", "docente", "estudiantesMatriculados", "id", "nombre", "periodo", "porcentajeMinimoPredeterminado", "seccion", "toleranciaMinutosPredeterminada"], Http.Propiedades(json));
        Assert.Equal(10, json.GetProperty("toleranciaMinutosPredeterminada").GetInt32());
        Assert.Equal(75m, json.GetProperty("porcentajeMinimoPredeterminado").GetDecimal());
        Assert.Equal(["codigoEmpleado", "id", "nombreCompleto"], Http.Propiedades(json.GetProperty("docente")));
        Assert.Equal($"QA-{s}", json.GetProperty("codigo").GetString());       // recortado
        Assert.Equal("[QA] Nueva", json.GetProperty("nombre").GetString());
        Assert.True(json.GetProperty("activa").GetBoolean());
        Assert.Equal(0, json.GetProperty("estudiantesMatriculados").GetInt32());
        Assert.Equal(GestionAcademicaFalsa.DocentePropioId, json.GetProperty("docente").GetProperty("id").GetInt32());

        // La Location funciona.
        var (get, getTexto) = await Enviar("GET", r.Headers.Location.AbsolutePath);
        using var __ = get;
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(texto, getTexto);
    }

    [Fact]
    public async Task PostEstudiante_201_LocationYDtoExacto_CorreoEnMinusculas()
    {
        var s = Sufijo();
        var (r, texto) = await Enviar("POST", "/api/estudiantes", GestionHttp.Json(new { numeroCuenta = $" QA-{s} ", nombreCompleto = " [QA] Nuevo ", emailInstitucional = $" N-{s}@QA.AulaCheck.TEST " }));
        using var _ = r;

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var json = Parse(texto);
        var id = json.GetProperty("id").GetInt32();
        Assert.Equal($"/api/estudiantes/{id}", r.Headers.Location!.AbsolutePath);
        Assert.Equal(["activo", "emailInstitucional", "id", "nombreCompleto", "numeroCuenta", "usuarioId"], Http.Propiedades(json));
        Assert.Equal($"n-{s.ToLowerInvariant()}@qa.aulacheck.test", json.GetProperty("emailInstitucional").GetString());
        Assert.Equal($"QA-{s}", json.GetProperty("numeroCuenta").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("usuarioId").ValueKind);
        Assert.True(json.GetProperty("activo").GetBoolean());

        var (get, _2) = await Enviar("GET", r.Headers.Location.AbsolutePath);
        using var __ = get;
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    [Fact]
    public async Task Matricula_201ConLocationDelListado_Luego409_Retirar200_Reactivar200SinLocation()
    {
        var a = factory.Academico.AgregarAsignatura("QA-" + Sufijo(), "[QA] M", "QA", "2026-III", GestionAcademicaFalsa.DocentePropioId);
        var e = factory.Academico.AgregarEstudiante("QA-" + Sufijo(), "[QA] M", $"m-{Sufijo()}@qa.aulacheck.test");
        var cuerpo = GestionHttp.Json(new { estudianteId = e.Id });

        var (alta, altaTexto) = await Enviar("POST", $"/api/asignaturas/{a.Id}/matriculas", cuerpo);
        using var _1 = alta;
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        Assert.Equal($"/api/asignaturas/{a.Id}/matriculas", alta.Headers.Location!.OriginalString);
        var m = Parse(altaTexto);
        Assert.Equal(["asignaturaId", "emailInstitucional", "estado", "estudianteId", "fechaMatriculaUtc", "nombreCompleto", "numeroCuenta"], Http.Propiedades(m));
        Assert.Equal("Activa", m.GetProperty("estado").GetString());
        Assert.EndsWith("Z", m.GetProperty("fechaMatriculaUtc").GetString(), StringComparison.Ordinal);

        var (dup, _) = await Enviar("POST", $"/api/asignaturas/{a.Id}/matriculas", cuerpo);
        using var _2 = dup;
        await Http.AssertProblemAsync(dup, HttpStatusCode.Conflict, "El estudiante ya tiene una matrícula activa en esta asignatura.");

        var (retiro, retiroTexto) = await Enviar("PATCH", $"/api/asignaturas/{a.Id}/matriculas/{e.Id}", GestionHttp.Json(new { estado = "Retirada" }));
        using var _3 = retiro;
        Assert.Equal(HttpStatusCode.OK, retiro.StatusCode);
        Assert.Equal("Retirada", Parse(retiroTexto).GetProperty("estado").GetString());

        var (reactiva, reactivaTexto) = await Enviar("POST", $"/api/asignaturas/{a.Id}/matriculas", cuerpo);
        using var _4 = reactiva;
        Assert.Equal(HttpStatusCode.OK, reactiva.StatusCode);
        Assert.Null(reactiva.Headers.Location);
        Assert.Equal("Activa", Parse(reactivaTexto).GetProperty("estado").GetString());
        Assert.Equal(m.GetProperty("fechaMatriculaUtc").GetString(), Parse(reactivaTexto).GetProperty("fechaMatriculaUtc").GetString());
    }

    // ---------- ProblemDetails 404 / 409 / 422 ----------

    public static TheoryData<string, string, string?, int, string> Problemas() => new()
    {
        { "GET", "/api/asignaturas/999999", null, 404, "La asignatura no existe." },
        { "PUT", "/api/asignaturas/999999", """{"codigo":"QA-X","nombre":"N","seccion":"QA","periodo":"P","docenteId":501}""", 404, "La asignatura no existe." },
        { "PATCH", "/api/asignaturas/999999/estado", """{"activa":true}""", 404, "La asignatura no existe." },
        { "DELETE", "/api/asignaturas/999999", null, 404, "La asignatura no existe." },
        { "GET", "/api/asignaturas/999999/matriculas", null, 404, "La asignatura no existe." },
        { "POST", "/api/asignaturas/999999/matriculas", """{"estudianteId":5002}""", 404, "La asignatura no existe." },
        { "POST", "/api/asignaturas/1001/matriculas", """{"estudianteId":999999}""", 404, "El estudiante no existe." },
        { "PATCH", "/api/asignaturas/1001/matriculas/5002", """{"estado":"Retirada"}""", 404, "El estudiante no está matriculado en esta asignatura." },
        { "PATCH", "/api/asignaturas/999999/matriculas/5001", """{"estado":"Retirada"}""", 404, "La asignatura no existe." },
        { "GET", "/api/estudiantes/999999", null, 404, "El estudiante no existe." },
        { "PUT", "/api/estudiantes/999999", """{"numeroCuenta":"QA-X","nombreCompleto":"N","emailInstitucional":"x@qa.aulacheck.test"}""", 404, "El estudiante no existe." },
        { "PATCH", "/api/estudiantes/999999/estado", """{"activo":true}""", 404, "El estudiante no existe." },
        { "DELETE", "/api/estudiantes/999999", null, 404, "El estudiante no existe." },
        { "POST", "/api/asignaturas", """{"codigo":"QA-PM1","nombre":"N","seccion":"QA","periodo":"2026-III","docenteId":502}""", 409, "Ya existe una asignatura con el código 'QA-PM1', la sección 'QA' y el periodo '2026-III'." },
        { "PUT", "/api/asignaturas/1002", """{"codigo":"QA-PM1","nombre":"N","seccion":"QA","periodo":"2026-III","docenteId":502}""", 409, "Ya existe una asignatura con el código 'QA-PM1', la sección 'QA' y el periodo '2026-III'." },
        { "POST", "/api/asignaturas", """{"codigo":"QA-PM1","nombre":"N","seccion":"QA","periodo":"2026-III","docenteId":777}""", 422, "El docente indicado no existe." },
        { "PUT", "/api/asignaturas/1002", """{"codigo":"QA-RED","nombre":"N","seccion":"QA","periodo":"2026-III","docenteId":777}""", 422, "El docente indicado no existe." },
        { "DELETE", "/api/asignaturas/1001", null, 409, "No se puede eliminar la asignatura porque tiene matrículas. Desactívela en su lugar." },
        { "DELETE", "/api/asignaturas/1003", null, 409, "No se puede eliminar la asignatura porque tiene sesiones de clase. Desactívela en su lugar." },
        { "POST", "/api/estudiantes", """{"numeroCuenta":"QA-0001","nombreCompleto":"N","emailInstitucional":"nuevo-x@qa.aulacheck.test"}""", 409, "Ya existe un estudiante con el número de cuenta 'QA-0001'." },
        { "POST", "/api/estudiantes", """{"numeroCuenta":"QA-NUEVO-X","nombreCompleto":"N","emailInstitucional":"UNO@qa.aulacheck.test"}""", 409, "Ya existe un estudiante con el correo institucional 'uno@qa.aulacheck.test'." },
        { "PUT", "/api/estudiantes/5002", """{"numeroCuenta":"QA-0001","nombreCompleto":"N","emailInstitucional":"dos@qa.aulacheck.test"}""", 409, "Ya existe un estudiante con el número de cuenta 'QA-0001'." },
        { "DELETE", "/api/estudiantes/5001", null, 409, "No se puede eliminar el estudiante porque tiene matrículas. Desactívelo en su lugar." },
        { "POST", "/api/asignaturas/1001/matriculas", """{"estudianteId":5001}""", 409, "El estudiante ya tiene una matrícula activa en esta asignatura." },
    };

    [Theory]
    [MemberData(nameof(Problemas))]
    public async Task ProblemDetails_ConDetailEnEspanol_YSinEscribir(string metodo, string ruta, string? json, int codigo, string detail)
    {
        var antes = factory.Academico.Guardados;
        var (r, _) = await Enviar(metodo, ruta, json);
        using var __ = r;

        var root = await Http.AssertProblemAsync(r, (HttpStatusCode)codigo, detail);

        Assert.Equal(antes, factory.Academico.Guardados);
        Assert.True(root.TryGetProperty("traceId", out _));
        Assert.Equal(
            codigo switch { 404 => "Not Found", 409 => "Conflict", _ => "Unprocessable Entity" },
            root.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Matricular_AsignaturaInactiva_422_EstudianteInactivo_422()
    {
        var inactiva = factory.Academico.AgregarAsignatura("QA-" + Sufijo(), "[QA] Inactiva", "QA", "2026-III", GestionAcademicaFalsa.DocentePropioId, activa: false);
        var inactivo = factory.Academico.AgregarEstudiante("QA-" + Sufijo(), "[QA] Inactivo", $"i-{Sufijo()}@qa.aulacheck.test", activo: false);

        var (r1, _) = await Enviar("POST", $"/api/asignaturas/{inactiva.Id}/matriculas", GestionHttp.Json(new { estudianteId = GestionAcademicaFalsa.EstudianteLibreId }));
        var (r2, _) = await Enviar("POST", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", GestionHttp.Json(new { estudianteId = inactivo.Id }));
        using var _1 = r1;
        using var _2 = r2;

        await Http.AssertProblemAsync(r1, HttpStatusCode.UnprocessableEntity, "La asignatura está inactiva y no admite matrículas.");
        await Http.AssertProblemAsync(r2, HttpStatusCode.UnprocessableEntity, "El estudiante está inactivo y no se puede matricular.");
    }

    [Fact]
    public async Task PatchMatricula_ReactivarEnAsignaturaInactiva_422()
    {
        var a = factory.Academico.AgregarAsignatura("QA-" + Sufijo(), "[QA] R", "QA", "2026-III", GestionAcademicaFalsa.DocentePropioId, activa: false);
        factory.Academico.AgregarMatricula(a.Id, GestionAcademicaFalsa.EstudianteLibreId, EstadoMatricula.Retirada);

        var (r, _) = await Enviar("PATCH", $"/api/asignaturas/{a.Id}/matriculas/{GestionAcademicaFalsa.EstudianteLibreId}", GestionHttp.Json(new { estado = "Activa" }));
        using var __ = r;

        await Http.AssertProblemAsync(r, HttpStatusCode.UnprocessableEntity, "La asignatura está inactiva y no admite matrículas.");
    }

    // ---------- Listados ----------

    [Fact]
    public async Task ListadoPaginado_Formato_PorDefecto_YPaginaPosteriorALaUltima()
    {
        var (r, texto) = await Enviar("GET", "/api/asignaturas");
        using var _1 = r;
        var json = Parse(texto);
        Assert.Equal(["items", "pagina", "tamano", "total"], Http.Propiedades(json));
        Assert.Equal(1, json.GetProperty("pagina").GetInt32());
        Assert.Equal(20, json.GetProperty("tamano").GetInt32());
        var total = json.GetProperty("total").GetInt32();
        Assert.True(total >= 3);

        var (fuera, fueraTexto) = await Enviar("GET", "/api/estudiantes?pagina=999&tamano=5");
        using var _2 = fuera;
        var f = Parse(fueraTexto);
        Assert.Equal(0, f.GetProperty("items").GetArrayLength());
        Assert.True(f.GetProperty("total").GetInt32() >= 2);
        Assert.Equal(999, f.GetProperty("pagina").GetInt32());
        Assert.Equal(5, f.GetProperty("tamano").GetInt32());
    }

    [Fact]
    public async Task Docentes_ListaOrdenadaPorNombre_SinDatosSensibles()
    {
        var (r, texto) = await Enviar("GET", "/api/docentes");
        using var _ = r;

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var lista = Parse(texto).EnumerateArray().ToList();
        Assert.All(lista, d => Assert.Equal(["codigoEmpleado", "departamento", "email", "id", "nombreCompleto", "usuarioId"], Http.Propiedades(d)));
        var nombres = lista.Select(d => d.GetProperty("nombreCompleto").GetString()!).ToList();
        Assert.Equal(nombres.Order(StringComparer.OrdinalIgnoreCase), nombres);
    }

    // ---------- Docente: solo las suyas ----------

    [Fact]
    public async Task Docente_SoloVeSusAsignaturas_YLaAjenaEs404ComoUnaInexistente()
    {
        var (lista, listaTexto) = await Enviar("GET", "/api/asignaturas?tamano=100", token: Docente);
        using var _1 = lista;
        var docentes = Parse(listaTexto).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("docente").GetProperty("id").GetInt32()).Distinct().ToList();
        Assert.Equal([GestionAcademicaFalsa.DocentePropioId], docentes);

        var (ajena, ajenaTexto) = await Enviar("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaAjenaId}", token: Docente);
        var (inexistente, inexistenteTexto) = await Enviar("GET", "/api/asignaturas/999999", token: Docente);
        var (matriculasAjena, _) = await Enviar("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaAjenaId}/matriculas", token: Docente);
        var (propia, _) = await Enviar("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", token: Docente);
        using var _2 = ajena;
        using var _3 = inexistente;
        using var _4 = matriculasAjena;
        using var _5 = propia;

        await Http.AssertProblemAsync(ajena, HttpStatusCode.NotFound, "La asignatura no existe.");
        await Http.AssertProblemAsync(matriculasAjena, HttpStatusCode.NotFound, "La asignatura no existe.");
        Assert.Equal(HttpStatusCode.OK, propia.StatusCode);

        // Mismo cuerpo salvo el traceId: no revela que la ajena existe.
        static string SinTrace(string t) => System.Text.RegularExpressions.Regex.Replace(t, "\"traceId\":\"[^\"]*\"", string.Empty);
        Assert.Equal(SinTrace(inexistenteTexto), SinTrace(ajenaTexto));
    }

    // ---------- Rutas me frente a {id:int} ----------

    [Fact]
    public async Task RutasMe_SiguenFuncionando_YNoChocanConId()
    {
        var estudiante = TokensDePrueba.Crear("Estudiante", DatosFalsos.EstudianteId);

        var (mis, misTexto) = await Enviar("GET", "/api/estudiantes/me/matriculas", token: estudiante);
        var (misDoc, _) = await Enviar("GET", "/api/docentes/me/asignaturas", token: Docente);
        var (adminMe, _) = await Enviar("GET", "/api/estudiantes/me/matriculas");
        var (adminMeDoc, _) = await Enviar("GET", "/api/docentes/me/asignaturas");
        var (texto, _) = await Enviar("GET", "/api/estudiantes/me");
        var (noEntero, _) = await Enviar("GET", "/api/asignaturas/abc");
        var (noEnteroEst, _) = await Enviar("GET", "/api/estudiantes/abc");
        using var _1 = mis;
        using var _2 = misDoc;
        using var _3 = adminMe;
        using var _4 = adminMeDoc;
        using var _5 = texto;
        using var _6 = noEntero;
        using var _7 = noEnteroEst;

        Assert.Equal(HttpStatusCode.OK, mis.StatusCode);
        Assert.Equal("QA-PM1", Assert.Single(Parse(misTexto).EnumerateArray().ToList()).GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.OK, misDoc.StatusCode);
        await Http.AssertProblemAsync(adminMe, HttpStatusCode.Forbidden, Http.DetalleProhibido);
        await Http.AssertProblemAsync(adminMeDoc, HttpStatusCode.Forbidden, Http.DetalleProhibido);
        Assert.Equal(HttpStatusCode.NotFound, texto.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noEntero.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noEnteroEst.StatusCode);
    }

    // ---------- Desactivar estudiante con usuario vinculado (fakes) ----------

    [Fact]
    public async Task DesactivarEstudianteConUsuario_SuTokenDa401_YAlReactivarVuelveA200()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);
        var e = factory.Academico.AgregarEstudiante("QA-" + Sufijo(), "[QA] Vinculado", $"v-{Sufijo()}@qa.aulacheck.test", usuario: usuario);
        var token = TokensDePrueba.Crear("Estudiante", usuario.Id, sst: usuario.SelloSeguridad.ToString("D"));

        var (antes, _) = await Enviar("GET", "/api/estudiantes/me/matriculas", token: token);
        var (baja, bajaTexto) = await Enviar("PATCH", $"/api/estudiantes/{e.Id}/estado", GestionHttp.Json(new { activo = false }));
        var (despues, _) = await Enviar("GET", "/api/estudiantes/me/matriculas", token: token);
        var (me, _) = await Enviar("GET", "/api/auth/me", token: token);
        var (alta, _) = await Enviar("PATCH", $"/api/estudiantes/{e.Id}/estado", GestionHttp.Json(new { activo = true }));
        var (otraVez, _) = await Enviar("GET", "/api/estudiantes/me/matriculas", token: token);
        using var _1 = antes;
        using var _2 = baja;
        using var _3 = despues;
        using var _4 = me;
        using var _5 = alta;
        using var _6 = otraVez;

        Assert.Equal(HttpStatusCode.OK, antes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        Assert.False(Parse(bajaTexto).GetProperty("activo").GetBoolean());
        Assert.Equal(usuario.Id, Parse(bajaTexto).GetProperty("usuarioId").GetInt32());
        await Http.AssertNoAutenticadoAsync(despues);
        await Http.AssertNoAutenticadoAsync(me);
        Assert.Equal(HttpStatusCode.OK, alta.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otraVez.StatusCode);
    }

    [Fact]
    public async Task DeleteEstudianteConUsuarioVinculado_409()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);
        var e = factory.Academico.AgregarEstudiante("QA-" + Sufijo(), "[QA] Vinculado", $"w-{Sufijo()}@qa.aulacheck.test", usuario: usuario);

        var (r, _) = await Enviar("DELETE", $"/api/estudiantes/{e.Id}");
        using var __ = r;

        await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, "No se puede eliminar el estudiante porque tiene un usuario vinculado. Desactívelo en su lugar.");
    }

    [Fact]
    public async Task DeleteSinDependencias_204SinCuerpo_YLuego404()
    {
        var a = factory.Academico.AgregarAsignatura("QA-" + Sufijo(), "[QA] Borrar", "QA", "2026-III", GestionAcademicaFalsa.DocentePropioId);
        var e = factory.Academico.AgregarEstudiante("QA-" + Sufijo(), "[QA] Borrar", $"b-{Sufijo()}@qa.aulacheck.test");

        var (ra, ta) = await Enviar("DELETE", $"/api/asignaturas/{a.Id}");
        var (re, te) = await Enviar("DELETE", $"/api/estudiantes/{e.Id}");
        var (ga, _) = await Enviar("GET", $"/api/asignaturas/{a.Id}");
        var (ge, _) = await Enviar("GET", $"/api/estudiantes/{e.Id}");
        using var _1 = ra;
        using var _2 = re;
        using var _3 = ga;
        using var _4 = ge;

        Assert.Equal(HttpStatusCode.NoContent, ra.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, re.StatusCode);
        Assert.Empty(ta);
        Assert.Empty(te);
        Assert.Equal(HttpStatusCode.NotFound, ga.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ge.StatusCode);
    }

    // ---------- Nunca datos sensibles ----------

    [Fact]
    public async Task OpenApi_NingunEsquemaExponeHashNiSello()
    {
        using var client = factory.CreateClient();
        var texto = await client.GetStringAsync("/openapi/v1.json");

        Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selloSeguridad", texto, StringComparison.OrdinalIgnoreCase);
        foreach (var ruta in new[] { "/api/asignaturas", "/api/asignaturas/{id}", "/api/asignaturas/{id}/estado", "/api/asignaturas/{id}/matriculas", "/api/asignaturas/{id}/matriculas/{estudianteId}", "/api/estudiantes", "/api/estudiantes/{id}", "/api/estudiantes/{id}/estado", "/api/docentes" })
        {
            Assert.Contains($"\"{ruta}\"", texto, StringComparison.Ordinal);
        }
    }

    // ---------- La suite con fakes no toca la base ----------

    [Fact]
    public void FakeApiFactory_NingunServicioDePersistenciaEsDeInfrastructure()
    {
        using var scope = factory.Services.CreateScope();
        Type[] servicios =
        [
            typeof(IUsuarioRepository), typeof(IPerfilesAcademicos), typeof(IConsultasUsuarios), typeof(IConsultasAcademicas),
            typeof(ISesionesRepository), typeof(IUnidadDeTrabajo), typeof(IAsignaturasRepository), typeof(IEstudiantesRepository),
            typeof(IMatriculasRepository), typeof(IConsultasDocentes),
        ];
        var infraestructura = typeof(AulaCheckDbContext).Assembly;

        Assert.All(servicios, s => Assert.NotEqual(infraestructura, scope.ServiceProvider.GetRequiredService(s).GetType().Assembly));
    }
}
