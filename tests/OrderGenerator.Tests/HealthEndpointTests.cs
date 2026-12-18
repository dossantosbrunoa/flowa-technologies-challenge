using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace OrderGenerator.Tests;

public class HealthEndpointTests(OrderGeneratorFactory factory)
    : IClassFixture<OrderGeneratorFactory>
{
    [Fact]
    public async Task GivenRunningApplication_WhenGettingHealth_ThenReturnsOkWithHealthyBody()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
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
