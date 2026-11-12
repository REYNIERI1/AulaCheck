using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// Matriz de permisos de la Fase 4 (docs/contrato-api.md, "Matriz de permisos (Fase 4)") con datos EN MEMORIA:
/// cada endpoint nuevo × {anónimo, Estudiante, Docente, Administrador}. Cada caso usa entidades recién creadas
/// (una asignatura del docente de la prueba y un estudiante libre), así los casos con escritura no se afectan entre sí.
/// En 401 y 403 se comprueba además que NO hubo escritura.
/// </summary>
public sealed class GestionPermisosTests(FakeApiFactory compartida) : IClassFixture<FakeApiFactory>
{
    private readonly FakeApiFactory factory = compartida;

    public static TheoryData<string, string, string, int> Matriz()
    {
        var datos = new TheoryData<string, string, string, int>();
        void Fila(string metodo, string ruta, int anonimo, int estudiante, int docente, int admin)
        {
            datos.Add(metodo, ruta, "Anonimo", anonimo);
            datos.Add(metodo, ruta, "Estudiante", estudiante);
            datos.Add(metodo, ruta, "Docente", docente);
            datos.Add(metodo, ruta, "Administrador", admin);
        }

        Fila("POST", "/api/auth/logout", 401, 204, 204, 204);
        Fila("POST", "/api/auth/logout-all", 401, 204, 204, 204);
        Fila("GET", "/api/docentes", 401, 403, 403, 200);
        Fila("GET", "/api/asignaturas", 401, 403, 200, 200);
        Fila("GET", "/api/asignaturas/{a}", 401, 403, 200, 200);
        Fila("GET", "/api/asignaturas/{a}/matriculas", 401, 403, 200, 200);
        Fila("POST", "/api/asignaturas", 401, 403, 403, 201);
        Fila("PUT", "/api/asignaturas/{a}", 401, 403, 403, 200);
        Fila("PATCH", "/api/asignaturas/{a}/estado", 401, 403, 403, 200);
        Fila("DELETE", "/api/asignaturas/{a}", 401, 403, 403, 204);
        Fila("POST", "/api/asignaturas/{a}/matriculas", 401, 403, 403, 201);
        Fila("PATCH", "/api/asignaturas/{a}/matriculas/{e}", 401, 403, 403, 200);
        Fila("GET", "/api/estudiantes", 401, 403, 403, 200);
        Fila("GET", "/api/estudiantes/{e}", 401, 403, 403, 200);
        Fila("POST", "/api/estudiantes", 401, 403, 403, 201);
        Fila("PUT", "/api/estudiantes/{e}", 401, 403, 403, 200);
        Fila("PATCH", "/api/estudiantes/{e}/estado", 401, 403, 403, 200);
        Fila("DELETE", "/api/estudiantes/{e}", 401, 403, 403, 204);

        // Fase 3: siguen igual y no chocan con {id:int}.
        Fila("GET", "/api/docentes/me/asignaturas", 401, 403, 200, 403);
        Fila("GET", "/api/estudiantes/me/matriculas", 401, 200, 403, 403);
        return datos;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisosFase4(string metodo, string plantilla, string rol, int esperado)
    {
        // logout-all rota el sello del usuario falso fijo: esas filas usan una API propia para no invalidar los
        // tokens de los demás casos de la clase.
        await using var propia = plantilla.StartsWith("/api/auth/", StringComparison.Ordinal) ? new FakeApiFactory() : null;
        var factory = propia ?? this.factory;

        var sufijo = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var asignatura = factory.Academico.AgregarAsignatura("QA-" + sufijo, "[QA] Permisos", "QA", "2026-III", GestionAcademicaFalsa.DocentePropioId);
        var estudiante = factory.Academico.AgregarEstudiante("QA-" + sufijo, "[QA] Permisos", $"p-{sufijo.ToLowerInvariant()}@qa.aulacheck.test");
        if (plantilla.EndsWith("/matriculas/{e}", StringComparison.Ordinal))
        {
            factory.Academico.AgregarMatricula(asignatura.Id, estudiante.Id);
        }

        var ruta = plantilla.Replace("{a}", asignatura.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{e}", estudiante.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        var cuerpo = Cuerpo(metodo, plantilla, estudiante.Id, sufijo);
        var guardadosAntes = factory.Academico.Guardados;
        var revocacionesAntes = factory.Sesiones.Revocaciones + factory.Sesiones.Rotaciones;

        using var client = factory.CreateClient();
        using var response = await GestionHttp.EnviarAsync(client, metodo, ruta, GestionHttp.Token(rol), cuerpo);

        var texto = await response.Content.ReadAsStringAsync();
        Assert.True(esperado == (int)response.StatusCode, $"{metodo} {ruta} como {rol}: esperado {esperado}, obtenido {(int)response.StatusCode}: {texto}");
        switch (esperado)
        {
            case 401:
                await Http.AssertNoAutenticadoAsync(response);
                break;
            case 403:
                await Http.AssertProblemAsync(response, HttpStatusCode.Forbidden, Http.DetalleProhibido);
                break;
        }

        if (esperado is 401 or 403)
        {
            // Rechazado antes de llegar al servicio: no se escribió nada.
            Assert.Equal(guardadosAntes, factory.Academico.Guardados);
            Assert.Equal(revocacionesAntes, factory.Sesiones.Revocaciones + factory.Sesiones.Rotaciones);
        }

        GestionHttp.AssertSinDatosSensibles(texto, factory.Datos);
    }

    private static string? Cuerpo(string metodo, string plantilla, int estudianteId, string sufijo)
    {
        if (metodo is "GET" or "DELETE" || plantilla.StartsWith("/api/auth/", StringComparison.Ordinal))
        {
            return null;
        }

        return plantilla switch
        {
            "/api/asignaturas" or "/api/asignaturas/{a}" => GestionHttp.Json(new { codigo = "QA-N" + sufijo, nombre = "[QA] Nueva", seccion = "QA", periodo = "2026-III", docenteId = GestionAcademicaFalsa.DocentePropioId }),
            "/api/asignaturas/{a}/estado" => GestionHttp.Json(new { activa = false }),
            "/api/asignaturas/{a}/matriculas" => GestionHttp.Json(new { estudianteId }),
            "/api/asignaturas/{a}/matriculas/{e}" => GestionHttp.Json(new { estado = "Retirada" }),
            "/api/estudiantes" or "/api/estudiantes/{e}" => GestionHttp.Json(new { numeroCuenta = "QA-N" + sufijo, nombreCompleto = "[QA] Nuevo", emailInstitucional = $"n-{sufijo}@qa.aulacheck.test" }),
            "/api/estudiantes/{e}/estado" => GestionHttp.Json(new { activo = false }),
            _ => throw new ArgumentOutOfRangeException(nameof(plantilla), plantilla, null),
        };
    }

    [Fact]
    public async Task DocenteSinFicha_ListaVacia_Y404EnDetalleYMatriculas()
    {
        using var client = factory.CreateClient();
        var token = GestionHttp.Token("DocenteSinFicha");

        using var lista = await GestionHttp.EnviarAsync(client, "GET", "/api/asignaturas", token);
        using var detalle = await GestionHttp.EnviarAsync(client, "GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}", token);
        using var matriculas = await GestionHttp.EnviarAsync(client, "GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", token);

        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        var json = await Http.JsonAsync(lista);
        Assert.Equal(0, json.GetProperty("items").GetArrayLength());
        Assert.Equal(0, json.GetProperty("total").GetInt32());
        await Http.AssertProblemAsync(detalle, HttpStatusCode.NotFound, "La asignatura no existe.");
        await Http.AssertProblemAsync(matriculas, HttpStatusCode.NotFound, "La asignatura no existe.");
    }

    [Theory]
    [InlineData("administrador")]
    [InlineData("ADMINISTRADOR")]
    [InlineData("Admin")]
    public async Task RolConOtraGrafia_NoPuedeEscribir_403(string rol)
    {
        using var client = factory.CreateClient();
        var antes = factory.Academico.Guardados;

        using var r = await GestionHttp.EnviarAsync(
            client,
            "POST",
            "/api/estudiantes",
            TokensDePrueba.Crear(rol, DatosFalsos.AdminId),
            GestionHttp.Json(new { numeroCuenta = "QA-ROL", nombreCompleto = "[QA] Rol", emailInstitucional = "rol@qa.aulacheck.test" }));

        await Http.AssertProblemAsync(r, HttpStatusCode.Forbidden, Http.DetalleProhibido);
        Assert.Equal(antes, factory.Academico.Guardados);
    }
}
