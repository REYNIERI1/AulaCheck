using System.Net;
using AulaCheck.Domain.Enums;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>
/// Logs seguros: tras un login exitoso, uno fallido, uno con correo inexistente y peticiones con token válido,
/// manipulado y de otro rol, ningún log contiene la contraseña, el accessToken, el PasswordHash ni la cabecera
/// Authorization; el correo del intento fallido aparece enmascarado.
/// </summary>
public sealed class LogsSegurosTests(FakeApiFactory configuracionEntregada, LogsTraceApiFactory trace)
    : IClassFixture<FakeApiFactory>, IClassFixture<LogsTraceApiFactory>
{
    private const string PasswordIncorrecta = "Qa.Incorrecta-Secreta-7781!";
    private const string PasswordInexistente = "Qa.OtraSecreta-9932!";
    private const string CorreoInexistente = "zz-noexiste-qa@qa.aulacheck.test";

    /// <summary>Ejecuta el escenario y devuelve los valores que nunca deben aparecer en los logs.</summary>
    private static async Task<(string[] Secretos, string[] Correos)> EjecutarEscenarioAsync(FakeApiFactory factory)
    {
        using var client = factory.CreateClient();
        var victima = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);

        using var ok = await Http.LoginAsync(client, "docente@qa.aulacheck.test", DatosFalsos.Password);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var token = (await Http.JsonAsync(ok)).GetProperty("accessToken").GetString()!;

        using var fallido = await Http.LoginAsync(client, victima.Email, PasswordIncorrecta);
        Assert.Equal(HttpStatusCode.Unauthorized, fallido.StatusCode);
        using var inexistente = await Http.LoginAsync(client, CorreoInexistente, PasswordInexistente);
        Assert.Equal(HttpStatusCode.Unauthorized, inexistente.StatusCode);

        using var me = await Http.GetAsync(client, "/api/auth/me", token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var manipulado = TokensDePrueba.ManipularFirma(token);
        using var mal = await Http.GetAsync(client, "/api/auth/me", manipulado);
        Assert.Equal(HttpStatusCode.Unauthorized, mal.StatusCode);
        using var prohibido = await Http.GetAsync(client, "/api/usuarios", token);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        var secretos = new[]
        {
            token,
            token.Split('.')[1],     // payload
            token.Split('.')[2],     // firma
            manipulado.Split('.')[2],
            DatosFalsos.PasswordHash,
            "Bearer ey",
        };
        var credenciales = new[] { DatosFalsos.Password, PasswordIncorrecta, PasswordInexistente, victima.Email, CorreoInexistente };
        return (secretos, credenciales);
    }

    private static List<string> Fugas(IEnumerable<CapturaDeLogs.EntradaLog> entradas, IEnumerable<string> valores)
        => entradas
            .SelectMany(e => valores.Where(v => e.TextoCompleto.Contains(v, StringComparison.Ordinal))
                .Select(v => $"[{e.Categoria}/{e.Nivel}/{e.EventoId}] ({v[..Math.Min(6, v.Length)]}…) {e.Mensaje}"))
            .ToList();

    [Fact]
    public async Task Logs_ConLaConfiguracionEntregada_NoContienenSecretosYEnmascaranElCorreo()
    {
        var (secretos, credenciales) = await EjecutarEscenarioAsync(configuracionEntregada);
        var entradas = configuracionEntregada.Logs.Entradas;

        Assert.NotEmpty(entradas);
        var fugas = Fugas(entradas, secretos.Concat(credenciales));
        Assert.True(fugas.Count == 0, "Fugas en los logs:\n" + string.Join("\n", fugas));

        Assert.Contains(entradas, e => e.Mensaje.Contains("qa***@qa.aulacheck.test", StringComparison.Ordinal));
        Assert.Contains(entradas, e => e.Mensaje.Contains("zz***@qa.aulacheck.test", StringComparison.Ordinal));
        Assert.Contains(entradas, e => e.EventoId == 1001 && e.Mensaje.Contains($"UsuarioId={DatosFalsos.DocenteId}", StringComparison.Ordinal));
    }
    /// <summary>
    /// REGRESIÓN D-03 (corregido). Con TODOS los niveles (Trace, incluido Microsoft.AspNetCore), después de un login
    /// exitoso y de uno fallido, ningún mensaje contiene contraseñas, el accessToken, el PasswordHash, la cabecera
    /// Authorization ni los correos completos de los intentos fallidos. Tampoco el evento 102 de ControllerActionInvoker.
    /// </summary>
    [Fact]
    public async Task Regresion_D03_EnTrace_NingunLogContieneSecretosNiCorreosCompletos()
    {
        var (secretos, credenciales) = await EjecutarEscenarioAsync(trace);
        var entradas = trace.Logs.Entradas;

        // También el correo completo del login exitoso.
        var fugas = Fugas(entradas, secretos.Concat(credenciales).Append("docente@qa.aulacheck.test"));
        Assert.True(fugas.Count == 0, "Fugas en los logs (Trace):\n" + string.Join("\n", fugas));
    }

    /// <summary>
    /// REGRESIÓN D-03: el evento 102 de MVC se sigue emitiendo en Trace (la prueba es significativa), pero imprime
    /// <c>LoginRequest</c> con el correo enmascarado y <c>Password = ***</c>.
    /// </summary>
    [Fact]
    public async Task Regresion_D03_EnTrace_Evento102MuestraLoginRequestEnmascarado()
    {
        await EjecutarEscenarioAsync(trace);

        var evento102 = trace.Logs.Entradas.Where(EsEvento102DeMvc).Where(e => e.Mensaje.Contains("AuthController.Login", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(evento102);
        Assert.All(evento102, e => Assert.Contains("Password = ***", e.Mensaje, StringComparison.Ordinal));
        Assert.Contains(evento102, e => e.Mensaje.Contains("Email = do***@qa.aulacheck.test", StringComparison.Ordinal));
        Assert.Contains(evento102, e => e.Mensaje.Contains("Email = qa***@qa.aulacheck.test", StringComparison.Ordinal));
    }

    private static bool EsEvento102DeMvc(CapturaDeLogs.EntradaLog e)
        => e.Categoria == "Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker" && e.EventoId == 102 && e.Nivel == Microsoft.Extensions.Logging.LogLevel.Trace;
}
