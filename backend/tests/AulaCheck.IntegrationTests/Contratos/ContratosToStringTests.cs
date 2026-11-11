using AulaCheck.Api.Contracts;

namespace AulaCheck.IntegrationTests.Contratos;

/// <summary>
/// REGRESIÓN D-03 (pruebas unitarias, sin hospedar la API): el <c>ToString()</c> de los records de autenticación de la
/// API no expone contraseñas ni tokens, y enmascara el correo de <see cref="LoginRequest"/>.
/// Están en este proyecto porque AulaCheck.UnitTests no referencia AulaCheck.Api.
/// </summary>
public sealed class ContratosToStringTests
{
    private const string Password = "Qa.Secreta-ToString-2026!";
    private const string Token = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiI0MiJ9.firma-secreta-qa";

    [Theory]
    [InlineData("docente01@demo.aulacheck.test", "do***@demo.aulacheck.test")]
    [InlineData("  Docente01@Demo.AulaCheck.Test ", "do***@demo.aulacheck.test")]
    [InlineData("a@x.test", "a***@x.test")]
    public void LoginRequest_ToString_EnmascaraElCorreoYOcultaLaContrasena(string email, string enmascarado)
    {
        var texto = new LoginRequest { Email = email, Password = Password }.ToString();

        Assert.Contains("Email = " + enmascarado, texto, StringComparison.Ordinal);
        Assert.Contains("Password = ***", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(email.Trim(), texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LoginRequest_ToString_ConValoresNulos_NoFalla()
    {
        var texto = new LoginRequest().ToString();

        Assert.Contains("Password = ***", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void LoginResponse_ToString_OcultaElAccessToken()
    {
        var response = new LoginResponse(
            Token,
            "Bearer",
            new DateTime(2026, 11, 11, 19, 0, 0, DateTimeKind.Utc),
            3600,
            new LoginUserResponse(42, "docente01@demo.aulacheck.test", "[DEMO] Docente", "Docente"));

        var texto = response.ToString();

        Assert.Contains("AccessToken = ***", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("firma-secreta-qa", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", texto, StringComparison.Ordinal);
        Assert.Contains("TokenType = Bearer", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void LoginResponse_Igualdad_NoSeAfectaPorPrintMembers()
    {
        var expira = new DateTime(2026, 11, 11, 19, 0, 0, DateTimeKind.Utc);
        var user = new LoginUserResponse(1, "a@x.test", "[QA] A", "Docente");

        Assert.Equal(new LoginResponse(Token, "Bearer", expira, 3600, user), new LoginResponse(Token, "Bearer", expira, 3600, user));
        Assert.NotEqual(new LoginResponse(Token, "Bearer", expira, 3600, user), new LoginResponse(Token + "x", "Bearer", expira, 3600, user));
    }
}
