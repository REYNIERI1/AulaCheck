using System.Net;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// Fase 9 sin base (el repositorio de reportes es un proxy que falla si se usa): 401 y 403 por ruta y rol, y 400 de
/// validación del rango (desde &gt; hasta, más de 366 días, fechas sin zona) decididos antes de tocar la base.
/// </summary>
public sealed class ReportesPermisosTests(SesionesSinBaseApiFactory factory) : IClassFixture<SesionesSinBaseApiFactory>
{
    private static readonly string[] Gestion =
    [
        "/api/asignaturas/1/reportes/asistencia",
        "/api/asignaturas/1/reportes/asistencia.csv",
        "/api/sesiones/1/asistencia.csv",
        "/api/estudiantes/1/historial-asistencia",
        "/api/estudiantes/1/historial-asistencia.csv",
    ];

    private const string MiResumen = "/api/estudiantes/me/resumen-asistencia";

    public static TheoryData<string, string, int> Matriz()
    {
        var datos = new TheoryData<string, string, int>();
        foreach (var ruta in Gestion)
        {
            datos.Add(ruta, "Anonimo", 401);
            datos.Add(ruta, "Estudiante", 403);
        }

        datos.Add(MiResumen, "Anonimo", 401);
        datos.Add(MiResumen, "Administrador", 403);
        datos.Add(MiResumen, "Docente", 403);
        datos.Add(MiResumen, "DocenteSinFicha", 403);
        return datos;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisosFase9_401y403(string ruta, string rol, int esperado)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "GET", ruta, GestionHttp.Token(rol));
        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(r);
        }
        else
        {
            await Http.AssertProblemAsync(r, (HttpStatusCode)esperado, Http.DetalleProhibido);
        }
    }

    [Fact]
    public async Task TokenAlterado_401_EnTodas()
    {
        using var client = factory.CreateClient();
        foreach (var (ruta, rol) in Gestion.Select(x => (x, "Administrador")).Append((MiResumen, "Estudiante")))
        {
            using var r = await Http.GetConAuthorizationAsync(client, ruta, "Bearer " + GestionHttp.Token(rol) + "x");
            await Http.AssertNoAutenticadoAsync(r);
        }
    }

    public static TheoryData<string, string> Invalidos()
    {
        var datos = new TheoryData<string, string>();
        foreach (var ruta in Gestion.Where(x => !x.StartsWith("/api/sesiones", StringComparison.Ordinal)).Append(MiResumen))
        {
            var rol = ruta == MiResumen ? "Estudiante" : "Administrador";
            datos.Add($"{ruta}?desde=2031-01-02T00:00:00Z&hasta=2031-01-01T00:00:00Z", rol); // desde > hasta
            datos.Add($"{ruta}?desde=2031-01-01T00:00:00Z&hasta=2032-01-02T00:00:01Z", rol); // 366 d + 1 s
            datos.Add($"{ruta}?desde=2031-01-01T00:00:00Z&hasta=2033-01-01T00:00:00Z", rol); // 731 d
            datos.Add($"{ruta}?desde=2031-01-01T00:00:00", rol); // sin zona
            datos.Add($"{ruta}?hasta=2031-01-01", rol); // sin zona
            datos.Add($"{ruta}?desde=no-es-fecha", rol);
        }

        return datos;
    }

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Validacion_400_AntesDeTocarLaBase(string ruta, string rol)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "GET", ruta, GestionHttp.Token(rol));
        var root = await Http.AssertProblemAsync(r, HttpStatusCode.BadRequest, null);
        Assert.True(root.TryGetProperty("errors", out var errores) && errores.EnumerateObject().Any(), root.ToString());
    }
}
