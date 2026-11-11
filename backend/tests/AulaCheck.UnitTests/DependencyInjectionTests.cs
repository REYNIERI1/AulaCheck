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

    [Fact]
    public void AddInfrastructure_ConConfiguracionNula_LanzaArgumentNullException()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => services.AddInfrastructure(null!));
    }
}
