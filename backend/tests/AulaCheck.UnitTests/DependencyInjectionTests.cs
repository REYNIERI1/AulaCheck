using AulaCheck.Application;
using AulaCheck.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.UnitTests;

/// <summary>Pruebas del registro de servicios de las capas Application e Infrastructure.</summary>
public class DependencyInjectionTests
{
    [Fact]
    public void AddApplication_SePuedeInvocarYDevuelveLaMismaColeccion()
    {
        var services = new ServiceCollection();

        var result = services.AddApplication();

        Assert.Same(services, result);
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider);
    }

    [Fact]
    public void AddInfrastructure_SePuedeInvocarYDevuelveLaMismaColeccion()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        var result = services.AddInfrastructure(configuration);

        Assert.Same(services, result);
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider);
    }

    private static IServiceCollection Registrar(Dictionary<string, string?> valores)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        return services.AddInfrastructure(configuration);
    }

    private static Dictionary<string, string?> ConBase(string baseDeDatos, string seguridad = "Integrated Security=True") => new()
    {
        ["ConnectionStrings:AulaCheckDb"] = $"Server=.;Database={baseDeDatos};{seguridad};Encrypt=True;TrustServerCertificate=True",
    };

    [Theory]
    [InlineData("AulaCheckDB")]
    [InlineData("AulaCheckFeria")]
    [InlineData("AulaCheckJitsi")]
    public void AddInfrastructure_ConBasePermitida_NoLanza(string baseDeDatos)
        => Registrar(ConBase(baseDeDatos));

    [Theory]
    [InlineData("PRUEBAS")]
    [InlineData("AulaCheckFeria2")]
    [InlineData("aulacheckferia")]
    [InlineData("AULACHECKDB")]
    [InlineData("AulaCheckDB2")]
    [InlineData("master")]
    public void AddInfrastructure_ConBaseNoPermitida_LanzaInvalidOperation(string baseDeDatos)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Registrar(ConBase(baseDeDatos)));

        Assert.Contains("AulaCheckDB", ex.Message, StringComparison.Ordinal);
        Assert.Contains("AulaCheckFeria", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddInfrastructure_ConBaseFeriaSinSeguridadIntegrada_LanzaInvalidOperation()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Registrar(ConBase("AulaCheckFeria", "User Id=sa;Password=x")));

        Assert.Contains("Integrated Security", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SeedPassword_Ausente_NoLanza()
        => Registrar(ConBase("AulaCheckFeria"));

    [Fact]
    public void SeedPassword_ConDocePlusCaracteres_NoLanza()
    {
        var valores = ConBase("AulaCheckFeria");
        valores["Database:SeedPassword"] = "123456789012";
        Registrar(valores);
    }

    [Fact]
    public void SeedPassword_MasCorta_LanzaSinImprimirElValor()
    {
        const string corta = "Corta-123"; // 9 caracteres
        var valores = ConBase("AulaCheckFeria");
        valores["Database:SeedPassword"] = corta;

        var ex = Assert.Throws<InvalidOperationException>(() => Registrar(valores));

        Assert.Contains("Database:SeedPassword", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(corta, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SeedPassword_MasCorta_LanzaAunSinCadenaDeConexion()
    {
        var valores = new Dictionary<string, string?> { ["Database:SeedPassword"] = "corta" };

        Assert.Throws<InvalidOperationException>(() => Registrar(valores));
    }

    private sealed class HasherRegistrador : AulaCheck.Application.Abstractions.Security.IPasswordHasher
    {
        public List<string> Recibidas { get; } = [];

        public string Hash(string password)
        {
            Recibidas.Add(password);
            return "hash";
        }

        public bool Verify(string hash, string password) => false;
    }

    private static string HashearConSembrador(string? contrasena)
    {
        var hasher = new HasherRegistrador();
        var seeder = new AulaCheck.Infrastructure.Persistence.Seed.DemoDataSeeder(hasher, contrasena);
        var metodo = typeof(AulaCheck.Infrastructure.Persistence.Seed.DemoDataSeeder).GetMethod(
            "NuevoAdministrador", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        metodo.Invoke(seeder, null);
        return Assert.Single(hasher.Recibidas);
    }

    [Fact]
    public void Sembrador_SinContrasena_UsaLaContrasenaDemo()
        => Assert.Equal(AulaCheck.Infrastructure.Persistence.Seed.DemoDataSeeder.DemoPassword, HashearConSembrador(null));

    [Fact]
    public void Sembrador_ConContrasena_UsaLaIndicada()
        => Assert.Equal("Contrasena-Feria-1", HashearConSembrador("Contrasena-Feria-1"));

    [Fact]
    public void Sembrador_ConContrasenaCorta_LanzaArgumentException()
        => Assert.Throws<ArgumentException>(
            () => new AulaCheck.Infrastructure.Persistence.Seed.DemoDataSeeder(new HasherRegistrador(), "corta"));

    [Fact]
    public void AddInfrastructure_ConConfiguracionNula_LanzaArgumentNullException()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => services.AddInfrastructure(null!));
    }
}
