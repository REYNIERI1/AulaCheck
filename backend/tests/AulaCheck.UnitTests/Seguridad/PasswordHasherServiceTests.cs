using AulaCheck.Infrastructure.Security;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>Pruebas de <see cref="PasswordHasherService"/> (PBKDF2, formato Identity V3).</summary>
public class PasswordHasherServiceTests
{
    private const string Clave = "Clave.Prueba2030!";
    private readonly PasswordHasherService _hasher = new();

    [Fact]
    public void Hash_NoContieneLaContrasenaYEsBase64V3()
    {
        var hash = _hasher.Hash(Clave);

        Assert.DoesNotContain(Clave, hash, StringComparison.Ordinal);
        var bytes = Convert.FromBase64String(hash);
        Assert.Equal(0x01, bytes[0]);
    }

    [Fact]
    public void HashYVerify_ContrasenaCorrecta_DaTrue()
    {
        Assert.True(_hasher.Verify(_hasher.Hash(Clave), Clave));
    }

    [Theory]
    [InlineData("clave.prueba2030!")]
    [InlineData("Clave.Prueba2030")]
    [InlineData("Clave.Prueba2030! ")]
    [InlineData("otra")]
    public void Verify_ContrasenaIncorrecta_DaFalse(string otra)
    {
        Assert.False(_hasher.Verify(_hasher.Hash(Clave), otra));
    }

    [Fact]
    public void Hash_DosVecesLaMismaContrasena_DaHashesDistintos_SalAleatoria()
    {
        var h1 = _hasher.Hash(Clave);
        var h2 = _hasher.Hash(Clave);

        Assert.NotEqual(h1, h2);
        Assert.True(_hasher.Verify(h1, Clave));
        Assert.True(_hasher.Verify(h2, Clave));

        // La sal (bytes 13..29) difiere.
        var s1 = Convert.FromBase64String(h1).AsSpan(13, 16).ToArray();
        var s2 = Convert.FromBase64String(h2).AsSpan(13, 16).ToArray();
        Assert.NotEqual(s1, s2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Hash_ContrasenaVacia_Lanza(string? password)
    {
        Assert.ThrowsAny<ArgumentException>(() => _hasher.Hash(password!));
    }

    [Theory]
    [InlineData(null, Clave)]
    [InlineData("", Clave)]
    [InlineData("AQAAAA==", Clave)]
    [InlineData("no-es-base64!!", Clave)]
    public void Verify_HashVacioOCorrupto_DaFalseSinLanzar(string? hash, string password)
    {
        Assert.False(_hasher.Verify(hash!, password));
    }

    [Fact]
    public void Verify_ContrasenaVacia_DaFalse()
    {
        var hash = _hasher.Hash(Clave);

        Assert.False(_hasher.Verify(hash, string.Empty));
        Assert.False(_hasher.Verify(hash, null!));
    }
}
