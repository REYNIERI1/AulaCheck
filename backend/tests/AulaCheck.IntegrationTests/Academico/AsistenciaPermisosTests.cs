using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// Fase 8: matriz de permisos (401/403) de los endpoints de asistencia y validaciones 400 del ajuste, decididas SIN
/// tocar la base (proxies <see cref="SinBase"/>). Los 404 de un docente ajeno y las lecturas reales están en
/// <c>AsistenciaE2ETests</c>.
/// </summary>
public sealed class AsistenciaPermisosTests(SesionesSinBaseApiFactory factory) : IClassFixture<SesionesSinBaseApiFactory>
{
    public static TheoryData<string, string, string?, string, int> Matriz()
    {
        var d = new TheoryData<string, string, string?, string, int>();
        foreach (var (metodo, ruta, cuerpo) in new (string, string, string?)[]
        {
            ("GET", "/api/sesiones/1/asistencia/vista-previa", null),
            ("POST", "/api/sesiones/1/asistencia/procesar", null),
            ("POST", "/api/sesiones/1/asistencia/recalcular", null),
            ("GET", "/api/sesiones/1/asistencia", null),
            ("GET", "/api/sesiones/1/asistencia/resumen", null),
            ("PATCH", "/api/sesiones/1/asistencia/2", "{\"estado\":\"Presente\",\"motivo\":\"x\"}"),
            ("GET", "/api/sesiones/1/asistencia/2/ajustes", null),
        })
        {
            d.Add(metodo, ruta, cuerpo, "Anonimo", 401);
            d.Add(metodo, ruta, cuerpo, "Estudiante", 403);
        }

        d.Add("GET", "/api/estudiantes/me/asistencias", null, "Anonimo", 401);
        d.Add("GET", "/api/estudiantes/me/asistencias", null, "Docente", 403);
        d.Add("GET", "/api/estudiantes/me/asistencias", null, "Administrador", 403);
        return d;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisosFase8_401y403(string metodo, string ruta, string? cuerpo, string rol, int esperado)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, GestionHttp.Token(rol), cuerpo);
        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(r);
        }
        else
        {
            await Http.AssertProblemAsync(r, (HttpStatusCode)esperado, Http.DetalleProhibido);
        }
    }

    [Theory]
    [InlineData("{\"estado\":\"Presente\"}")]
    [InlineData("{\"estado\":\"Presente\",\"motivo\":\"\"}")]
    [InlineData("{\"estado\":\"Presente\",\"motivo\":\"   \"}")]
    [InlineData("{\"motivo\":\"x\"}")]
    [InlineData("{\"estado\":\"presente\",\"motivo\":\"x\"}")]
    [InlineData("{\"estado\":\"Procesada\",\"motivo\":\"x\"}")]
    [InlineData("{\"estado\":\"Justificado\",\"motivo\":\"MOTIVO501\"}")]
    public async Task Ajuste_400_AntesDeTocarLaBase(string cuerpo)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "PATCH", "/api/sesiones/1/asistencia/2", GestionHttp.Token("Administrador"), cuerpo.Replace("MOTIVO501", new string('m', 501), StringComparison.Ordinal));
        await Http.AssertProblemAsync(r, HttpStatusCode.BadRequest, null);
    }
}
