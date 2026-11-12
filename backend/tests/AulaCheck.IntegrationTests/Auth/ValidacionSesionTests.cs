using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.IntegrationTests.Soporte;
using Xunit.Abstractions;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>
/// Fase 4 (parte A), con datos y sesiones EN MEMORIA: validación de sesión en TODOS los endpoints protegidos,
/// logout / logout-all, endpoints anónimos que no consultan la base y fallos de la base (500, no 401).
/// Cada prueba usa usuarios nuevos (<see cref="DatosFalsos.AgregarNuevo"/>) para no alterar las sesiones compartidas.
/// </summary>
public sealed class ValidacionSesionTests(FakeApiFactory factory, ITestOutputHelper output) : IClassFixture<FakeApiFactory>
{
    /// <summary>Endpoints protegidos: método, ruta, rol con el que responden 2xx y código esperado con una sesión válida.</summary>
    private static readonly (string Metodo, string Ruta, RolUsuario Rol, HttpStatusCode Exito)[] Protegidos =
    [
        ("GET", "/api/auth/me", RolUsuario.Administrador, HttpStatusCode.OK),
        ("GET", "/api/usuarios", RolUsuario.Administrador, HttpStatusCode.OK),
        ("GET", "/api/docentes/me/asignaturas", RolUsuario.Docente, HttpStatusCode.OK),
        ("GET", "/api/estudiantes/me/matriculas", RolUsuario.Estudiante, HttpStatusCode.OK),
        ("POST", "/api/auth/logout", RolUsuario.Estudiante, HttpStatusCode.NoContent),
        ("POST", "/api/auth/logout-all", RolUsuario.Docente, HttpStatusCode.NoContent),
    ];

    public static TheoryData<string, string> EndpointsPorEscenario()
    {
        var datos = new TheoryData<string, string>();
        string[] escenarios =
        [
            "SinSst", "SstDistinto", "SstNoEsGuid", "SstGuidEmpty", "SstVacio", "JtiRevocado", "SinJti", "JtiDe65",
            "UsuarioInactivo", "UsuarioInexistente",
        ];
        foreach (var escenario in escenarios)
        {
            foreach (var e in Protegidos)
            {
                datos.Add(e.Ruta, escenario);
            }
        }

        return datos;
    }

    public static TheoryData<string> RutasProtegidas()
    {
        var datos = new TheoryData<string>();
        foreach (var e in Protegidos)
        {
            datos.Add(e.Ruta);
        }

        return datos;
    }

    private static HttpRequestMessage Peticion(string metodo, string ruta, string? token)
    {
        var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient client, string ruta, string? token)
    {
        var e = Protegidos.Single(p => p.Ruta == ruta);
        using var request = Peticion(e.Metodo, ruta, token);
        return await client.SendAsync(request);
    }

    private static string TokenDe(Usuario u, string? jti = null)
        => TokensDePrueba.Crear(u.Rol.ToString(), u.Id, sst: u.SelloSeguridad.ToString("D"), jti: jti);

    private static string Jti(string token) => TokensDePrueba.LeerPayload(token).GetProperty("jti").GetString()!;

    private static DateTime Exp(string token)
        => DateTimeOffset.FromUnixTimeSeconds(TokensDePrueba.LeerPayload(token).GetProperty("exp").GetInt64()).UtcDateTime;

    // ---------- Control: con una sesión válida, cada endpoint protegido responde 2xx ----------

    [Theory]
    [MemberData(nameof(RutasProtegidas))]
    public async Task Control_SesionValida_2xx(string ruta)
    {
        var e = Protegidos.Single(p => p.Ruta == ruta);
        var usuario = factory.Datos.AgregarNuevo(e.Rol);
        using var client = factory.CreateClient();

        using var response = await EnviarAsync(client, ruta, TokenDe(usuario));

        Assert.Equal(e.Exito, response.StatusCode);
    }

    // ---------- Sesión inválida → 401 en TODOS los endpoints protegidos ----------

    [Theory]
    [MemberData(nameof(EndpointsPorEscenario))]
    public async Task SesionInvalida_401EnCadaEndpointProtegido(string ruta, string escenario)
    {
        var e = Protegidos.Single(p => p.Ruta == ruta);
        var usuario = factory.Datos.AgregarNuevo(e.Rol);
        var sello = usuario.SelloSeguridad;
        var rol = e.Rol.ToString();
        string token;
        switch (escenario)
        {
            case "SinSst":
                token = TokensDePrueba.Crear(rol, usuario.Id, sinSst: true); // token anterior a la Fase 4
                break;
            case "SstDistinto":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: Guid.NewGuid().ToString("D"));
                break;
            case "SstNoEsGuid":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: "no-es-un-guid");
                break;
            case "SstGuidEmpty":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: Guid.Empty.ToString("D"));
                break;
            case "SstVacio":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: string.Empty);
                break;
            case "JtiRevocado":
                token = TokenDe(usuario);
                factory.Sesiones.Revocados[Jti(token)] = new TokenRevocado(Jti(token), usuario.Id, Exp(token), DateTime.UtcNow);
                break;
            case "SinJti":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: sello.ToString("D"), sinJti: true);
                break;
            case "JtiDe65":
                token = TokensDePrueba.Crear(rol, usuario.Id, sst: sello.ToString("D"), jti: new string('a', 65));
                break;
            case "UsuarioInactivo":
                token = TokenDe(usuario);
                usuario.Desactivar();
                break;
            case "UsuarioInexistente":
                token = TokensDePrueba.Crear(rol, 900_000 + usuario.Id, sst: sello.ToString("D"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(escenario), escenario, null);
        }

        var revocadosAntes = factory.Sesiones.Revocados.Count(r => r.Value.UsuarioId == usuario.Id);
        using var client = factory.CreateClient();

        using var response = await EnviarAsync(client, ruta, token);

        await Http.AssertNoAutenticadoAsync(response);

        // El 401 no tuvo efectos: ni revocó el token ni rotó el sello.
        Assert.Equal(revocadosAntes, factory.Sesiones.Revocados.Count(r => r.Value.UsuarioId == usuario.Id));
        Assert.Equal(sello, factory.Sesiones.SelloDe(usuario.Id));
    }

    [Theory]
    [InlineData("/api/auth/logout")]
    [InlineData("/api/auth/logout-all")]
    public async Task LogoutSinToken_401(string ruta)
    {
        using var client = factory.CreateClient();
        var antes = factory.Sesiones.Revocaciones + factory.Sesiones.Rotaciones;

        using var response = await client.PostAsync(ruta, content: null);

        await Http.AssertNoAutenticadoAsync(response);
        Assert.Equal(antes, factory.Sesiones.Revocaciones + factory.Sesiones.Rotaciones);
    }

    [Theory]
    [InlineData("/api/auth/logout")]
    [InlineData("/api/auth/logout-all")]
    public async Task LogoutConTokenInvalido_401(string ruta)
    {
        using var client = factory.CreateClient();

        using var basura = await client.SendAsync(Peticion("POST", ruta, "no-es-un-jwt"));
        using var otraClave = await client.SendAsync(Peticion("POST", ruta, TokensDePrueba.Crear("Docente", DatosFalsos.DocenteId, clave: new byte[64])));

        await Http.AssertNoAutenticadoAsync(basura);
        await Http.AssertNoAutenticadoAsync(otraClave);
    }

    [Theory]
    [InlineData("/api/auth/logout")]
    [InlineData("/api/auth/logout-all")]
    public async Task LogoutConGet_405(string ruta)
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Peticion("GET", ruta, TokenDe(usuario)));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(usuario.SelloSeguridad, factory.Sesiones.SelloDe(usuario.Id));
    }

    // ---------- Logout y logout-all (en memoria) ----------

    [Fact]
    public async Task Logout_204SinCuerpo_RevocaSoloEseTokenHastaSuExp()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);
        var a = TokenDe(usuario);
        var b = TokenDe(usuario);
        using var client = factory.CreateClient();

        using var logout = await client.SendAsync(Peticion("POST", "/api/auth/logout", a));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Empty(await logout.Content.ReadAsByteArrayAsync());
        var revocado = Assert.Single(factory.Sesiones.Revocados.Values, r => r.UsuarioId == usuario.Id);
        Assert.Equal(Jti(a), revocado.Jti);
        Assert.Equal(Exp(a), revocado.ExpiraEnUtc);

        using var meA = await Http.GetAsync(client, "/api/auth/me", a);
        using var matriculasA = await Http.GetAsync(client, "/api/estudiantes/me/matriculas", a);
        using var segundoLogout = await client.SendAsync(Peticion("POST", "/api/auth/logout", a));
        using var meB = await Http.GetAsync(client, "/api/auth/me", b);

        await Http.AssertNoAutenticadoAsync(meA);
        await Http.AssertNoAutenticadoAsync(matriculasA);
        await Http.AssertNoAutenticadoAsync(segundoLogout);
        Assert.Equal(HttpStatusCode.OK, meB.StatusCode);
        Assert.Equal(usuario.SelloSeguridad, factory.Sesiones.SelloDe(usuario.Id)); // logout no rota el sello
    }

    [Fact]
    public async Task LogoutAll_204_InvalidaTodosLosTokensYUnLoginNuevoFunciona()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Docente);
        var selloAnterior = usuario.SelloSeguridad;
        var a = TokenDe(usuario);
        var b = TokenDe(usuario);
        using var client = factory.CreateClient();

        using var logoutAll = await client.SendAsync(Peticion("POST", "/api/auth/logout-all", a));

        Assert.Equal(HttpStatusCode.NoContent, logoutAll.StatusCode);
        Assert.Empty(await logoutAll.Content.ReadAsByteArrayAsync());
        Assert.NotEqual(selloAnterior, factory.Sesiones.SelloDe(usuario.Id));
        Assert.DoesNotContain(factory.Sesiones.Revocados.Values, r => r.UsuarioId == usuario.Id); // no usa la lista de revocados

        foreach (var token in new[] { a, b })
        {
            using var me = await Http.GetAsync(client, "/api/auth/me", token);
            await Http.AssertNoAutenticadoAsync(me);
        }

        using var otraVez = await client.SendAsync(Peticion("POST", "/api/auth/logout-all", b));
        await Http.AssertNoAutenticadoAsync(otraVez);

        var nuevo = await Http.TokenAsync(client, usuario.Email, DatosFalsos.Password);
        Assert.Equal(factory.Sesiones.SelloDe(usuario.Id).ToString("D"), TokensDePrueba.LeerPayload(nuevo).GetProperty("sst").GetString());
        using var meNuevo = await Http.GetAsync(client, "/api/auth/me", nuevo);
        Assert.Equal(HttpStatusCode.OK, meNuevo.StatusCode);
    }

    [Fact]
    public async Task Login_EmiteSstIgualAlSelloActual()
    {
        using var client = factory.CreateClient();

        var token = await Http.TokenAsync(client, "estudiante@qa.aulacheck.test", DatosFalsos.Password);

        Assert.Equal(DatosFalsos.SelloInicial(DatosFalsos.EstudianteId).ToString("D"), TokensDePrueba.LeerPayload(token).GetProperty("sst").GetString());
    }

    [Fact]
    public async Task UsuarioReactivado_ElTokenVuelveAServir()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Administrador);
        var token = TokenDe(usuario);
        using var client = factory.CreateClient();

        usuario.Desactivar();
        using var inactivo = await Http.GetAsync(client, "/api/usuarios", token);
        usuario.Activar();
        using var reactivado = await Http.GetAsync(client, "/api/usuarios", token);

        await Http.AssertNoAutenticadoAsync(inactivo);
        Assert.Equal(HttpStatusCode.OK, reactivado.StatusCode);
    }

    // ---------- RBAC de logout y logout-all (regresión de la matriz con tokens que llevan sst) ----------

    [Theory]
    [InlineData("/api/auth/logout", "Anonimo", 401)]
    [InlineData("/api/auth/logout", "Administrador", 204)]
    [InlineData("/api/auth/logout", "Docente", 204)]
    [InlineData("/api/auth/logout", "Estudiante", 204)]
    [InlineData("/api/auth/logout-all", "Anonimo", 401)]
    [InlineData("/api/auth/logout-all", "Administrador", 204)]
    [InlineData("/api/auth/logout-all", "Docente", 204)]
    [InlineData("/api/auth/logout-all", "Estudiante", 204)]
    public async Task MatrizLogout_CualquierRolAutenticado(string ruta, string rol, int esperado)
    {
        string? token = null;
        if (rol != "Anonimo")
        {
            var usuario = factory.Datos.AgregarNuevo(Enum.Parse<RolUsuario>(rol));
            using var login = factory.CreateClient();
            token = await Http.TokenAsync(login, usuario.Email, DatosFalsos.Password);
        }

        using var client = factory.CreateClient();
        using var response = await client.SendAsync(Peticion("POST", ruta, token));

        Assert.Equal(esperado, (int)response.StatusCode);
        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(response);
        }
    }

    // ---------- Endpoints anónimos: NO consultan el repositorio de sesiones ----------

    [Fact]
    public async Task EndpointsAnonimos_NoConsultanElRepositorioDeSesiones_AunqueLleguenConToken()
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();
        var valido = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);
        string?[] tokens =
        [
            valido,
            TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId, sst: Guid.NewGuid().ToString("D")),
            TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId, sinSst: true),
            "token-basura",
            null,
        ];

        foreach (var token in tokens)
        {
            using (var health = await Http.GetAsync(client, "/health", token))
            {
                Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            }

            using (var openapi = await Http.GetAsync(client, "/openapi/v1.json", token))
            {
                Assert.Equal(HttpStatusCode.OK, openapi.StatusCode);
            }

            using (var swagger = await Http.GetAsync(client, "/swagger/index.html", token))
            {
                Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
            }

            using (var login = await Http.LoginAsync(client, "docente@qa.aulacheck.test", DatosFalsos.Password, token))
            {
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            }
        }

        Assert.Equal(0, propia.Sesiones.Llamadas);

        // Control: el contador funciona (un endpoint protegido sí consulta).
        using var me = await Http.GetAsync(client, "/api/auth/me", valido);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(1, propia.Sesiones.ConsultasEstado);
        Assert.Equal(1, propia.Sesiones.ConsultasRevocado);
    }

    [Fact]
    public async Task EndpointProtegido_UnaConsultaDeEstadoYUnaDeRevocadosPorPeticion()
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();
        var token = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);

        for (var i = 0; i < 5; i++)
        {
            using var r = await Http.GetAsync(client, "/api/usuarios", token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        Assert.Equal(5, propia.Sesiones.ConsultasEstado);
        Assert.Equal(5, propia.Sesiones.ConsultasRevocado);
    }

    [Fact]
    public async Task TokenSinSst_SeRechazaSinConsultarLaBase()
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();

        using var r = await Http.GetAsync(client, "/api/auth/me", TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId, sinSst: true));

        await Http.AssertNoAutenticadoAsync(r);
        Assert.Equal(0, propia.Sesiones.Llamadas);
    }

    /// <summary>
    /// Regresión O-1 (docs/qa/fase-4a-resultados.md): una petición con token a una ruta inexistente responde 404 SIN
    /// consultar la base (0 llamadas al repositorio de sesiones), también con la base caída. Incluye rutas que se
    /// parecen a las nuevas de la Fase 4 pero no cumplen la restricción <c>{id:int}</c>.
    /// </summary>
    [Theory]
    [InlineData("GET", "/api/no-existe")]
    [InlineData("GET", "/api/asignaturas/abc")]
    [InlineData("GET", "/api/estudiantes/abc")]
    [InlineData("GET", "/api/asignaturas/1/matriculas/abc/x")]
    [InlineData("POST", "/api/no-existe")]
    [InlineData("GET", "/api/estudiantes/me")]
    public async Task O1_RutaInexistenteConToken_404_SinConsultarLaBase(string metodo, string ruta)
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();

        using var r = await client.SendAsync(Peticion(metodo, ruta, TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId)));

        output.WriteLine($"{metodo} {ruta} con token: {(int)r.StatusCode}; llamadas al repositorio de sesiones: {propia.Sesiones.Llamadas}");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal(0, propia.Sesiones.Llamadas);

        // Con la base caída: sigue siendo 404 (antes de la corrección respondía 500).
        propia.Sesiones.Fallo = () => new TimeoutException("Simulación QA");
        using var caida = await client.SendAsync(Peticion(metodo, ruta, TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId)));
        using var caidaSinToken = await client.SendAsync(Peticion(metodo, ruta, null));
        Assert.Equal(HttpStatusCode.NotFound, caida.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, caidaSinToken.StatusCode);
        Assert.Equal(0, propia.Sesiones.Llamadas);
    }

    /// <summary>
    /// O-1 (endpoints de rechazo del enrutamiento): un método no permitido (405) con token tampoco consulta la base.
    /// </summary>
    [Theory]
    [InlineData("DELETE", "/api/docentes")]
    [InlineData("PUT", "/api/auth/me")]
    [InlineData("GET", "/api/auth/logout")]
    [InlineData("PATCH", "/api/asignaturas")]
    public async Task O1_MetodoNoPermitidoConToken_405_SinConsultarLaBase(string metodo, string ruta)
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();

        using var r = await client.SendAsync(Peticion(metodo, ruta, TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId)));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, r.StatusCode);
        Assert.Equal(0, propia.Sesiones.Llamadas);
    }

    [Fact]
    public async Task O1_Control_UnaRutaExistenteConTokenSiConsultaLaBase()
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();

        using var r = await Http.GetAsync(client, "/api/asignaturas/999999", TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId));

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);   // 404 del recurso, no de la ruta
        Assert.Equal(1, propia.Sesiones.ConsultasEstado);
        Assert.Equal(1, propia.Sesiones.ConsultasRevocado);
    }

    // ---------- Fallo de la base: 500, NUNCA 401 ----------

    [Theory]
    [MemberData(nameof(RutasProtegidas))]
    public async Task RepositorioDeSesionesLanza_500ConProblemDetails_No401(string ruta)
    {
        await using var propia = new FakeApiFactory();
        var e = Protegidos.Single(p => p.Ruta == ruta);
        var usuario = propia.Datos.AgregarNuevo(e.Rol);
        var token = TokenDe(usuario);
        propia.Sesiones.Fallo = () => new TimeoutException("Simulación QA: la base de datos no responde.");
        using var client = propia.CreateClient();

        using var response = await EnviarAsync(client, ruta, token);

        var problema = await Http.AssertProblemAsync(response, HttpStatusCode.InternalServerError, detail: null);
        Assert.Empty(response.Headers.WwwAuthenticate);
        Assert.DoesNotContain("Simulación QA", problema.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepositorioDeSesionesLanza_LosAnonimosSiguenFuncionando()
    {
        await using var propia = new FakeApiFactory();
        propia.Sesiones.Fallo = () => new TimeoutException("Simulación QA: la base de datos no responde.");
        using var client = propia.CreateClient();
        var token = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId);

        using var health = await Http.GetAsync(client, "/health", token);
        using var login = await Http.LoginAsync(client, "admin@qa.aulacheck.test", DatosFalsos.Password, token);
        using var sinToken = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await Http.AssertNoAutenticadoAsync(sinToken); // sin token no se consulta la base: 401 normal
    }

    [Theory]
    [InlineData("/api/auth/logout")]
    [InlineData("/api/auth/logout-all")]
    public async Task FalloAlEscribirLaRevocacion_500_No204(string ruta)
    {
        await using var propia = new FakeApiFactory();
        var usuario = propia.Datos.AgregarNuevo(RolUsuario.Estudiante);
        var token = TokenDe(usuario);
        propia.Sesiones.FalloAlEscribir = () => new TimeoutException("Simulación QA: fallo al escribir.");
        using var client = propia.CreateClient();

        using var response = await client.SendAsync(Peticion("POST", ruta, token));

        await Http.AssertProblemAsync(response, HttpStatusCode.InternalServerError, detail: null);

        // La sesión sigue siendo válida: no se perdió el token por un fallo de la base.
        propia.Sesiones.FalloAlEscribir = null;
        using var me = await Http.GetAsync(client, "/api/auth/me", token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Logs_ElRechazoDeSesionRegistraUsuarioYMotivoSinElToken()
    {
        await using var propia = new FakeApiFactory();
        using var client = propia.CreateClient();
        var token = TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId, sst: Guid.NewGuid().ToString("D"));

        using var r = await Http.GetAsync(client, "/api/auth/me", token);

        await Http.AssertNoAutenticadoAsync(r);
        var entrada = Assert.Single(propia.Logs.Entradas, x => x.Mensaje.Contains("validación de sesión", StringComparison.Ordinal));
        Assert.Contains("UsuarioId=" + DatosFalsos.AdminId.ToString(CultureInfo.InvariantCulture), entrada.Mensaje, StringComparison.Ordinal);
        Assert.Contains("SelloNoCoincide", entrada.Mensaje, StringComparison.Ordinal);
        Assert.All(propia.Logs.Entradas, x =>
        {
            Assert.DoesNotContain(token, x.TextoCompleto, StringComparison.Ordinal);
            Assert.DoesNotContain(token.Split('.')[2], x.TextoCompleto, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Logout_ConCuerpoJson_SeIgnoraY204()
    {
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);
        using var client = factory.CreateClient();
        using var request = Peticion("POST", "/api/auth/logout", TokenDe(usuario));
        request.Content = JsonContent.Create(new { cualquier = "cosa" });

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
