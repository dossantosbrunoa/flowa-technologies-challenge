using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OrderGenerator.Tests;

public class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task GivenRunningApplication_WhenGettingHealth_ThenReturnsOkWithHealthyBody()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
