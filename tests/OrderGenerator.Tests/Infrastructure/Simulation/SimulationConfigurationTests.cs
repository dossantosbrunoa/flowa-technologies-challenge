using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using OrderGenerator.Tests.Controllers;

namespace OrderGenerator.Tests.Infrastructure.Simulation;

/// <summary>End-to-end checks with the real simulated gateway wired by Program.</summary>
public class SimulationConfigurationTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("Accepted", HttpStatusCode.OK)]
    [InlineData("Rejected", HttpStatusCode.OK)]
    [InlineData("Unavailable", HttpStatusCode.ServiceUnavailable)]
    [InlineData("Timeout", HttpStatusCode.GatewayTimeout)]
    public async Task GivenDevelopmentWithConfiguredScenario_WhenPostingOrder_ThenReturnsScenarioStatus(
        string outcome, HttpStatusCode expected)
    {
        using var client = factory
            .WithWebHostBuilder(builder => builder
                .UseEnvironment("Development")
                .UseSetting("OrderSimulation:Outcome", outcome)
                .UseSetting("OrderSimulation:DelayMilliseconds", "0"))
            .CreateClient();

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task GivenProductionWithSimulationConfigured_WhenPostingOrder_ThenReturns503()
    {
        using var client = factory
            .WithWebHostBuilder(builder => builder
                .UseEnvironment("Production")
                .UseSetting("OrderSimulation:Outcome", "Accepted")
                .UseSetting("OrderSimulation:DelayMilliseconds", "0"))
            .CreateClient();

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task GivenProduction_WhenGettingHealth_ThenReturnsHealthy()
    {
        using var client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"))
            .CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
