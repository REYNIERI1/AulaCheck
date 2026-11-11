using System.Net;
using System.Security.Cryptography;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.IntegrationTests.Auth;

/// <summary>
/// Tokens inválidos → 401 (con WWW-Authenticate: Bearer y ProblemDetails). Se prueban contra
/// <c>/api/usuarios</c> (Administrador) para que un token aceptado por error se note como 200.
/// </summary>
public sealed class TokensInvalidosTests(SesionesFixture sesiones) : IClassFixture<SesionesFixture>
{
    private const string Ruta = "/api/usuarios";
    private const int Admin = DatosFalsos.AdminId;

    private async Task AssertRechazadoAsync(string token, string ruta = Ruta)
    {
        using var client = sesiones.Factory.CreateClient();
        using var response = await Http.GetAsync(client, ruta, token);
        await Http.AssertNoAutenticadoAsync(response);
    }

    [Fact]
    public async Task Control_TokenValidoDeAdministrador_200()
    {
        using var client = sesiones.Factory.CreateClient();
        using var response = await Http.GetAsync(client, Ruta, TokensDePrueba.Crear("Administrador", Admin));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(31)]     // apenas fuera de la tolerancia de 30 s
    [InlineData(60)]
    [InlineData(3600)]
    public async Task Expirado_MasAllaDelClockSkew_401(int segundosDesdeLaExpiracion)
    {
        var ahora = DateTime.UtcNow;
        var token = TokensDePrueba.Crear("Administrador", Admin, ahoraUtc: ahora.AddMinutes(-60).AddSeconds(-segundosDesdeLaExpiracion), expiraEn: TimeSpan.FromMinutes(60));

        await AssertRechazadoAsync(token);
    }

    [Fact]
    public async Task Expirado_DentroDelClockSkew_SeAcepta()
    {
        // exp hace 10 s: dentro de la tolerancia de 30 s del contrato.
        var token = TokensDePrueba.Crear("Administrador", Admin, ahoraUtc: DateTime.UtcNow.AddMinutes(-60).AddSeconds(-10), expiraEn: TimeSpan.FromMinutes(60));

        using var client = sesiones.Factory.CreateClient();
        using var response = await Http.GetAsync(client, Ruta, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task NbfEnElFuturo_MasAllaDelClockSkew_401()
    {
        var token = TokensDePrueba.Crear("Administrador", Admin, nbf: DateTime.UtcNow.AddMinutes(5));

        await AssertRechazadoAsync(token);
    }

    [Fact]
    public async Task SinExp_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.Crear("Administrador", Admin, sinExp: true));
    }

    [Fact]
    public async Task FirmaManipulada_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.ManipularFirma(sesiones.Tokens["Administrador"]));
    }

    [Fact]
    public async Task SinFirmaPeroConAlgHS256_401()
    {
        var partes = sesiones.Tokens["Administrador"].Split('.');
        await AssertRechazadoAsync(partes[0] + "." + partes[1] + ".");
    }

    [Fact]
    public async Task PayloadManipulado_RolCambiadoAAdministradorSinVolverAFirmar_401()
    {
        var token = TokensDePrueba.ManipularPayload(
            sesiones.Tokens["Estudiante"],
            json => json.Replace("\"role\":\"Estudiante\"", "\"role\":\"Administrador\"", StringComparison.Ordinal));

        await AssertRechazadoAsync(token);
    }

    [Fact]
    public async Task PayloadManipulado_SubCambiadoSinVolverAFirmar_401()
    {
        var token = TokensDePrueba.ManipularPayload(
            sesiones.Tokens["Docente"],
            json => json.Replace($"\"sub\":\"{DatosFalsos.DocenteId}\"", $"\"sub\":\"{DatosFalsos.EstudianteId}\"", StringComparison.Ordinal));

        await AssertRechazadoAsync(token, "/api/auth/me");
    }

    [Fact]
    public async Task AlgNoneSinFirma_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.SinFirma("Administrador", Admin));
        await AssertRechazadoAsync(TokensDePrueba.SinFirma("Administrador", Admin), "/api/auth/me");
    }

    [Fact]
    public async Task FirmadoConOtraClave_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.Crear("Administrador", Admin, clave: RandomNumberGenerator.GetBytes(64)));
    }

    [Fact]
    public async Task OtroIssuer_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.Crear("Administrador", Admin, issuer: "Otro.Emisor"));
    }

    [Fact]
    public async Task OtraAudiencia_401()
    {
        await AssertRechazadoAsync(TokensDePrueba.Crear("Administrador", Admin, audience: "Otra.Audiencia"));
    }

    [Theory]
    [InlineData(SecurityAlgorithms.HmacSha512)]
    [InlineData(SecurityAlgorithms.HmacSha384)]
    public async Task OtroAlgoritmoConLaMismaClave_401(string algoritmo)
    {
        await AssertRechazadoAsync(TokensDePrueba.Crear("Administrador", Admin, algoritmo: algoritmo));
    }

    [Theory]
    [InlineData("no-es-un-jwt")]
    [InlineData("abc.def")]
    [InlineData("a.b.c")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30")]
    [InlineData("...")]
    public async Task MalFormado_401(string token)
    {
        await AssertRechazadoAsync(token);
    }

    [Fact]
    public async Task BearerSinToken_401()
    {
        using var client = sesiones.Factory.CreateClient();
        using var response = await Http.GetConAuthorizationAsync(client, Ruta, "Bearer ");
        await Http.AssertNoAutenticadoAsync(response);
    }

    [Theory]
    [InlineData("Basic YWRtaW46Y2xhdmU=")]
    [InlineData("Token {0}")]
    [InlineData("JWT {0}")]
    [InlineData("{0}")]           // token sin esquema
    [InlineData("Bearer{0}")]     // sin espacio
    public async Task EsquemaDistintoDeBearer_401(string formato)
    {
        using var client = sesiones.Factory.CreateClient();
        var valor = string.Format(System.Globalization.CultureInfo.InvariantCulture, formato, sesiones.Tokens["Administrador"]);

        using var response = await Http.GetConAuthorizationAsync(client, Ruta, valor);

        await Http.AssertNoAutenticadoAsync(response);
    }

    [Fact]
    public async Task TokenEnLaQueryString_NoSeAcepta_401()
    {
        using var client = sesiones.Factory.CreateClient();
        using var response = await client.GetAsync(Ruta + "?access_token=" + sesiones.Tokens["Administrador"]);
        await Http.AssertNoAutenticadoAsync(response);
    }

    [Fact]
    public async Task TokenInvalidoEnEndpointAnonimo_NoAfecta()
    {
        using var client = sesiones.Factory.CreateClient();
        using var response = await Http.GetAsync(client, "/health", "token-basura");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
