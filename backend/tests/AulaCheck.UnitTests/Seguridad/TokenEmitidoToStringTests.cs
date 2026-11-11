using AulaCheck.Application.Abstractions.Security;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>REGRESIÓN D-03: <see cref="TokenEmitido"/>.ToString() no expone el token.</summary>
public sealed class TokenEmitidoToStringTests
{
    private const string Token = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiI0MiJ9.firma-secreta-qa";

    [Fact]
    public void ToString_OcultaElAccessTokenYConservaLosDemasDatos()
    {
        var emitido = new TokenEmitido(Token, new DateTime(2026, 11, 11, 19, 0, 0, DateTimeKind.Utc), 3600);

        var texto = emitido.ToString();

        Assert.Contains("AccessToken = ***", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("firma-secreta-qa", texto, StringComparison.Ordinal);
        Assert.Contains("2026-11-11T19:00:00.0000000Z", texto, StringComparison.Ordinal);
        Assert.Contains("ExpiresInSeconds = 3600", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void SesionIniciada_ToString_NoExponeElTokenAnidado()
    {
        var sesion = new Application.Auth.SesionIniciada(
            new TokenEmitido(Token, DateTime.UnixEpoch, 60),
            new Application.Auth.UsuarioAutenticado(1, "a@x.test", "[QA] A", "Docente"));

        Assert.DoesNotContain(Token, sesion.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Igualdad_NoSeAfectaPorPrintMembers()
    {
        var a = new TokenEmitido(Token, DateTime.UnixEpoch, 60);

        Assert.Equal(a, new TokenEmitido(Token, DateTime.UnixEpoch, 60));
        Assert.NotEqual(a, new TokenEmitido(Token + "x", DateTime.UnixEpoch, 60));
    }
}
