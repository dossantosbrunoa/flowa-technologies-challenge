using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using OrderGenerator.Application.Orders;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Infrastructure.Simulation;

namespace OrderGenerator.Tests.Infrastructure.Simulation;

public class SimulatedOrderSubmissionGatewayTests
{
    private static readonly Order AnyOrder = new(Guid.NewGuid(), Symbol.PETR4, OrderSide.Buy, 100, 10.00m);

    [Theory]
    [InlineData("Accepted", SubmissionOutcome.Accepted)]
    [InlineData("Rejected", SubmissionOutcome.Rejected)]
    [InlineData("Unavailable", SubmissionOutcome.Unavailable)]
    [InlineData("Timeout", SubmissionOutcome.Unknown)]
    [InlineData("rejected", SubmissionOutcome.Rejected)]
    public async Task GivenDevelopmentWithConfiguredOutcome_WhenSubmitting_ThenReturnsThatOutcome(
        string configured, SubmissionOutcome expected)
    {
        var gateway = Create(Environments.Development, configured);

        var outcome = await gateway.SubmitAsync(AnyOrder, CancellationToken.None);

        Assert.Equal(expected, outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Unknown")]
    [InlineData("1")]
    public async Task GivenDevelopmentWithMissingOrInvalidOutcome_WhenSubmitting_ThenReturnsUnavailable(
        string? configured)
    {
        var gateway = Create(Environments.Development, configured);

        var outcome = await gateway.SubmitAsync(AnyOrder, CancellationToken.None);

        Assert.Equal(SubmissionOutcome.Unavailable, outcome);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task GivenEnvironmentOtherThanDevelopment_WhenSubmitting_ThenReturnsUnavailable(
        string environmentName)
    {
        var gateway = Create(environmentName, "Accepted");

        var outcome = await gateway.SubmitAsync(AnyOrder, CancellationToken.None);

        Assert.Equal(SubmissionOutcome.Unavailable, outcome);
    }

    private static SimulatedOrderSubmissionGateway Create(string environmentName, string? outcome) =>
        new(
            Options.Create(new OrderSimulationOptions { Outcome = outcome, DelayMilliseconds = 0 }),
            new HostingEnvironment { EnvironmentName = environmentName });
}
