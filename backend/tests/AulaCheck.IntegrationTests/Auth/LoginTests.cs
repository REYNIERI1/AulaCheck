using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using AulaCheck.Domain.Enums;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary><c>POST /api/auth/login</c> con datos falsos (sin base de datos).</summary>
public sealed class LoginTests(FakeApiFactory factory) : IClassFixture<FakeApiFactory>
{
    private const string Email = "docente@qa.aulacheck.test";

    [Fact]
    public async Task Login_200_TieneLaFormaExactaDeLoginResponse()
    {
        using var client = factory.CreateClient();
        var antes = DateTimeOffset.UtcNow;

        using var response = await Http.LoginAsync(client, Email, DatosFalsos.Password);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["accessToken", "expiresAtUtc", "expiresInSeconds", "tokenType", "user"], Http.Propiedades(json));
        Assert.Equal("Bearer", json.GetProperty("tokenType").GetString());
        Assert.Equal(3600, json.GetProperty("expiresInSeconds").GetInt32());

        var expiraTexto = json.GetProperty("expiresAtUtc").GetString()!;
        Assert.EndsWith("Z", expiraTexto, StringComparison.Ordinal);
        var expira = DateTimeOffset.Parse(expiraTexto, CultureInfo.InvariantCulture);
        Assert.InRange(expira, antes.AddSeconds(3600 - 2), DateTimeOffset.UtcNow.AddSeconds(3600 + 1));

        var user = json.GetProperty("user");
        Assert.Equal(["email", "id", "nombreCompleto", "rol"], Http.Propiedades(user));
        Assert.Equal(DatosFalsos.DocenteId, user.GetProperty("id").GetInt32());
        Assert.Equal(Email, user.GetProperty("email").GetString());
        Assert.Equal("[QA] Usuario 2", user.GetProperty("nombreCompleto").GetString());
        Assert.Equal("Docente", user.GetProperty("rol").GetString());

        // El token es un JWT HS256 firmado con la clave de PRUEBA y su exp coincide con expiresAtUtc.
        var token = json.GetProperty("accessToken").GetString()!;
        var validacion = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = TokensDePrueba.Issuer,
            ValidAudience = TokensDePrueba.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(TokensDePrueba.ClaveBytes),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        });
        Assert.True(validacion.IsValid, validacion.Exception?.Message);
        Assert.Equal("HS256", TokensDePrueba.LeerCabecera(token).GetProperty("alg").GetString());
        var payload = TokensDePrueba.LeerPayload(token);
        Assert.Equal(expira.ToUnixTimeSeconds(), payload.GetProperty("exp").GetInt64());
        Assert.Equal(payload.GetProperty("iat").GetInt64() + 3600, payload.GetProperty("exp").GetInt64());
        Assert.Equal("501", payload.GetProperty("docente_id").GetString());
    }

    [Theory]
    [InlineData("  DOCENTE@QA.AulaCheck.TEST")]
    [InlineData("Docente@Qa.Aulacheck.Test  ")]
    public async Task Login_EmailConMayusculasOEspacios_SeNormaliza(string email)
    {
        using var client = factory.CreateClient();

        using var response = await Http.LoginAsync(client, email, DatosFalsos.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_PasswordDeExactamente128_NoEs400()
    {
        using var client = factory.CreateClient();

        using var response = await Http.LoginAsync(client, "noexiste@qa.aulacheck.test", new string('x', 128));

        await Http.AssertProblemAsync(response, HttpStatusCode.Unauthorized, Http.DetalleCredenciales);
    }

    public static TheoryData<string, string[]> CuerposInvalidos => new()
    {
        { "{}", ["Email", "Password"] },
        { """{"email":"","password":""}""", ["Email", "Password"] },
        { """{"email":null,"password":null}""", ["Email", "Password"] },
        { """{"email":"docente@qa.aulacheck.test"}""", ["Password"] },
        { """{"password":"x"}""", ["Email"] },
        { """{"email":"no-es-un-correo","password":"x"}""", ["Email"] },
        { """{"email":"@qa.aulacheck.test","password":"x"}""", ["Email"] },
        { $$"""{"email":"docente@qa.aulacheck.test","password":"{{new string('p', 129)}}"}""", ["Password"] },
        { $$"""{"email":"{{new string('a', 240)}}@qa.aulacheck.test","password":"x"}""", ["Email"] }, // 258 caracteres
    };

    [Theory]
    [MemberData(nameof(CuerposInvalidos))]
    public async Task Login_400_ValidationProblemDetailsConLasPropiedadesEnErrors(string cuerpo, string[] campos)
    {
        using var client = factory.CreateClient();
        using var content = new StringContent(cuerpo, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/auth/login", content);
        var json = await Http.AssertProblemAsync(response, HttpStatusCode.BadRequest, detail: null);

        var errores = json.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToList();
        foreach (var campo in campos)
        {
            Assert.Contains(errores, e => string.Equals(e, campo, StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(campos.Length, errores.Count);
    }

    [Fact]
    public async Task Login_JsonMalFormado_Es400()
    {
        using var client = factory.CreateClient();
        using var content = new StringContent("{\"email\": ", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/auth/login", content);

        await Http.AssertProblemAsync(response, HttpStatusCode.BadRequest, detail: null);
    }

    [Fact]
    public async Task Login_401_MismoCuerpoParaCorreoInexistenteContrasenaIncorrectaEInactivo()
    {
        using var client = factory.CreateClient();
        // Contraseña incorrecta en un usuario propio de esta prueba (no afecta a los demás).
        var victima = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);

        using var inexistente = await Http.LoginAsync(client, "noexiste@qa.aulacheck.test", DatosFalsos.Password);
        using var incorrecta = await Http.LoginAsync(client, victima.Email, "Otra.Clave-2026!");
        using var inactivo = await Http.LoginAsync(client, "inactivo@qa.aulacheck.test", DatosFalsos.Password);

        var cuerpos = new List<string>();
        foreach (var r in new[] { inexistente, incorrecta, inactivo })
        {
            var json = await Http.AssertProblemAsync(r, HttpStatusCode.Unauthorized, Http.DetalleCredenciales);
            // Se compara todo salvo traceId (distinto por petición).
            cuerpos.Add(string.Join(";", json.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}")));
        }

        Assert.Single(cuerpos.Distinct(StringComparer.Ordinal));
        Assert.Equal(1, victima.IntentosFallidosConsecutivos);

        // Observación (no exigido por el contrato, que pide WWW-Authenticate solo en el 401 de sesión):
        // el 401 de login no incluye WWW-Authenticate.
        Assert.All(new[] { inexistente, incorrecta, inactivo }, r => Assert.Empty(r.Headers.WwwAuthenticate));
    }

    [Fact]
    public async Task Login_Bloqueo_CincoIncorrectasDan401YLaSextaDa429ConRetryAfter()
    {
        using var client = factory.CreateClient();
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Docente);

        for (var i = 1; i <= 5; i++)
        {
            using var r = await Http.LoginAsync(client, usuario.Email, "Incorrecta." + i);
            await Http.AssertProblemAsync(r, HttpStatusCode.Unauthorized, Http.DetalleCredenciales);
        }

        Assert.NotNull(usuario.BloqueadoHastaUtc);

        using var sexta = await Http.LoginAsync(client, usuario.Email, "Incorrecta.6");
        await Http.AssertProblemAsync(sexta, HttpStatusCode.TooManyRequests, Http.DetalleDemasiados);
        Assert.InRange(Http.RetryAfterSegundos(sexta), 890, 900);

        // Ni la contraseña correcta entra mientras dura el bloqueo.
        using var correcta = await Http.LoginAsync(client, usuario.Email, DatosFalsos.Password);
        await Http.AssertProblemAsync(correcta, HttpStatusCode.TooManyRequests, Http.DetalleDemasiados);
        Http.RetryAfterSegundos(correcta);
    }

    [Fact]
    public async Task Login_ExitosoTrasFallos_ReiniciaElContador()
    {
        using var client = factory.CreateClient();
        var usuario = factory.Datos.AgregarNuevo(RolUsuario.Estudiante);

        for (var i = 0; i < 4; i++)
        {
            (await Http.LoginAsync(client, usuario.Email, "Incorrecta")).Dispose();
        }

        Assert.Equal(4, usuario.IntentosFallidosConsecutivos);
        using var ok = await Http.LoginAsync(client, usuario.Email, DatosFalsos.Password);

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(0, usuario.IntentosFallidosConsecutivos);
        Assert.NotNull(usuario.UltimoAccesoUtc);
    }

    [Fact]
    public async Task Login_ConUnTokenInvalidoEnLaCabecera_SigueSiendoAnonimoYFunciona()
    {
        using var client = factory.CreateClient();

        using var response = await Http.LoginAsync(client, Email, DatosFalsos.Password, bearer: "token-basura");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// REGRESIÓN D-04 (corregido). Un cliente ANÓNIMO con método o Content-Type incorrecto en el login recibe 405/415
    /// (no 401), igual que un cliente con token.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Regresion_D04_LoginConMetodoOContentTypeIncorrecto_405Y415(bool conToken)
    {
        using var client = factory.CreateClient();
        var token = conToken ? TokensDePrueba.Crear("Estudiante", DatosFalsos.EstudianteId) : null;

        using var get = await Http.GetAsync(client, "/api/auth/login", token);

        using var form = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("email=a@b.c&password=x", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        if (token is not null)
        {
            form.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        using var formResponse = await client.SendAsync(form);

        using var texto = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("""{"email":"a@b.c","password":"x"}""", Encoding.UTF8, "text/plain"),
        };
        using var textoResponse = await client.SendAsync(texto);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, formResponse.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, textoResponse.StatusCode);
        Assert.Empty(get.Headers.WwwAuthenticate);
        Assert.Empty(formResponse.Headers.WwwAuthenticate);
    }

    /// <summary>REGRESIÓN D-04: las acciones protegidas siguen exigiendo token (401) y las rutas inexistentes dan 404.</summary>
    [Theory]
    [InlineData("GET", "/api/auth/me", 401)]
    [InlineData("GET", "/api/usuarios", 401)]
    [InlineData("GET", "/api/docentes/me/asignaturas", 401)]
    [InlineData("GET", "/api/estudiantes/me/matriculas", 401)]
    [InlineData("GET", "/api/no-existe", 404)]
    [InlineData("GET", "/api/usuarios/123", 404)]
    [InlineData("POST", "/api/no-existe", 404)]
    [InlineData("GET", "/ruta-que-no-existe", 404)]
    public async Task Regresion_D04_AnonimoEnAccionesProtegidasYRutasInexistentes(string metodo, string ruta, int esperado)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), ruta));

        Assert.Equal(esperado, (int)response.StatusCode);
        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(response);
        }
    }

    /// <summary>
    /// REGRESIÓN D-04: un método no soportado en una ruta protegida, sin token, no revela datos ni concede acceso
    /// (405 o 401, nunca 2xx).
    /// </summary>
    [Theory]
    [InlineData("POST", "/api/usuarios")]
    [InlineData("DELETE", "/api/auth/me")]
    [InlineData("PUT", "/api/docentes/me/asignaturas")]
    public async Task Regresion_D04_MetodoNoSoportadoEnRutaProtegida_NoEs2xx(string metodo, string ruta)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(metodo), ruta));

        Assert.True(response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.Unauthorized, $"Obtenido {(int)response.StatusCode}");
    }

    [Fact]
    public async Task Login_SinCuerpo_415()
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/auth/login"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Login_ContenidoConJsonContent_DeserializaCamelCase()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/login", new { Email, Password = DatosFalsos.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
