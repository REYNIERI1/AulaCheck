using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// REGRESIÓN D-B1 con datos EN MEMORIA y TODOS los logs habilitados (Trace, como en D-03): crear, editar, listar,
/// matricular, retirar y desactivar un estudiante no deja en ningún log su número de cuenta, su nombre ni su correo
/// en claro (el evento 102 de MVC registra los argumentos de la acción con su <c>ToString()</c>).
/// </summary>
public sealed class LogsGestionTraceTests
{
    [Fact]
    public async Task CrudDeEstudiante_ConLogsTrace_NingunLogContieneDatosPersonalesEnClaro()
    {
        await using var factory = new LogsTraceApiFactory();
        using var client = factory.CreateClient();
        var admin = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);
        const string cuenta = "QA-77889911";
        const string nombre = "[QA] Valentina Ruiz Trace";
        const string correo = "valentina.ruiz@qa.aulacheck.test";
        const string cuenta2 = "QA-77889922";
        const string nombre2 = "[QA] Valentina Ruiz Editada";
        const string correo2 = "valentina.editada@qa.aulacheck.test";

        using var alta = await GestionHttp.EnviarAsync(client, "POST", "/api/estudiantes", admin,
            GestionHttp.Json(new { numeroCuenta = cuenta, nombreCompleto = nombre, emailInstitucional = correo }));
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var id = (await Http.JsonAsync(alta)).GetProperty("id").GetInt32();

        var pasos = new (string Metodo, string Ruta, string? Json, HttpStatusCode Esperado)[]
        {
            ("GET", $"/api/estudiantes/{id}", null, HttpStatusCode.OK),
            // El texto de "buscar" es un argumento escalar de la acción: se registra tal cual en Trace (observación O-B7),
            // por eso aquí se busca un texto que no es dato personal.
            ("GET", "/api/estudiantes?buscar=qa.aulacheck", null, HttpStatusCode.OK),
            ("PUT", $"/api/estudiantes/{id}", GestionHttp.Json(new { numeroCuenta = cuenta2, nombreCompleto = nombre2, emailInstitucional = correo2 }), HttpStatusCode.OK),
            ("POST", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", GestionHttp.Json(new { estudianteId = id }), HttpStatusCode.Created),
            ("GET", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas", null, HttpStatusCode.OK),
            ("PATCH", $"/api/asignaturas/{GestionAcademicaFalsa.AsignaturaPropiaId}/matriculas/{id}", GestionHttp.Json(new { estado = "Retirada" }), HttpStatusCode.OK),
            ("PATCH", $"/api/estudiantes/{id}/estado", GestionHttp.Json(new { activo = false }), HttpStatusCode.OK),
            ("POST", "/api/estudiantes", GestionHttp.Json(new { numeroCuenta = cuenta2, nombreCompleto = nombre2, emailInstitucional = correo2 }), HttpStatusCode.Conflict),
            ("GET", "/api/docentes", null, HttpStatusCode.OK),
        };
        foreach (var (metodo, ruta, json, esperado) in pasos)
        {
            using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, admin, json);
            Assert.True(esperado == r.StatusCode, $"{metodo} {ruta}: {(int)r.StatusCode}");
        }

        var entradas = factory.Logs.Entradas;

        // Control: el evento 102 (argumentos de la acción) sí se registró, ya enmascarado.
        Assert.Contains(entradas, e => e.EventoId == 102 && e.TextoCompleto.Contains("EstudianteRequest {", StringComparison.Ordinal)
            && e.TextoCompleto.Contains("EmailInstitucional = va***@qa.aulacheck.test", StringComparison.Ordinal));

        foreach (var sensible in new[] { cuenta, nombre, correo, cuenta2, nombre2, correo2, "valentina.ruiz", "Valentina", "77889911", "77889922" })
        {
            var con = entradas.Where(e => e.TextoCompleto.Contains(sensible, StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.True(
                con.Count == 0,
                $"'{sensible}' aparece en {con.Count} entradas: " + string.Join(" | ", con.Select(e => $"{e.Categoria}({e.EventoId},{e.Nivel})").Distinct()));
        }
    }
}
