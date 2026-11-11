using AulaCheck.Integrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests;

/// <summary>Pruebas de <see cref="IntegrationOptions"/> y de <c>AddIntegrations</c>.</summary>
public class IntegrationOptionsTests
{
    [Fact]
    public void SectionName_EsIntegrations()
    {
        Assert.Equal("Integrations", IntegrationOptions.SectionName);
    }

    [Fact]
    public void ValoresPorDefecto_SonSimulated()
    {
        var options = new IntegrationOptions();

        Assert.Equal("Simulated", IntegrationOptions.SimulatedMode);
        Assert.Equal("Simulated", options.CanvasMode);
        Assert.Equal("Simulated", options.ZoomMode);
    }

    [Fact]
    public void AddIntegrations_EnlazaLaSeccionDeConfiguracion()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Integrations:CanvasMode"] = "CanvasDePrueba",
                ["Integrations:ZoomMode"] = "ZoomDePrueba",
            })
            .Build();

        using var provider = new ServiceCollection()
            .AddIntegrations(configuration)
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<IntegrationOptions>>().Value;

        Assert.Equal("CanvasDePrueba", options.CanvasMode);
        Assert.Equal("ZoomDePrueba", options.ZoomMode);
    }

    [Fact]
    public void AddIntegrations_SinSeccion_ConservaLosValoresPorDefecto()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        using var provider = new ServiceCollection()
            .AddIntegrations(configuration)
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<IntegrationOptions>>().Value;

        Assert.Equal(IntegrationOptions.SimulatedMode, options.CanvasMode);
        Assert.Equal(IntegrationOptions.SimulatedMode, options.ZoomMode);
    }
}
