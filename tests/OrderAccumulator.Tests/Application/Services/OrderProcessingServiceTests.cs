using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Services;

public class OrderProcessingServiceTests
{
    private static readonly Order Order = new("ORDER-1", Symbol.PETR4, OrderSide.Buy, 100, 35.50m);

    [Fact]
    public void GivenAcceptedConfigured_WhenProcessing_ThenOrderIsAccepted()
    {
        using var provider = BuildProvider("Accepted");

        var result = provider.GetRequiredService<IOrderProcessingService>().Process(Order);

        Assert.True(result.IsAccepted);
        Assert.Null(result.RejectionReason);
    }

    [Theory]
    [InlineData("Rejected")]
    [InlineData("")]
    [InlineData(null)]
    public void GivenRejectedOrNotConfigured_WhenProcessing_ThenOrderIsRejectedAsProvisional(string? outcome)
    {
        using var provider = BuildProvider(outcome);
        provider.GetRequiredService<IStartupValidator>().Validate();

        var result = provider.GetRequiredService<IOrderProcessingService>().Process(Order);

        Assert.False(result.IsAccepted);
        Assert.Equal("Provisional rejection: exposure is not evaluated yet.", result.RejectionReason);
    }

    [Fact]
    public void GivenUndefinedOutcome_WhenValidatedOnStart_ThenValidationFailsWithKeyMessage()
    {
        using var provider = BuildProvider("5");

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Equal(["ProvisionalOrderResponse:Outcome must be Accepted or Rejected."], exception.Failures);
    }

    private static ServiceProvider BuildProvider(string? outcome)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ProvisionalOrderResponse:Outcome"] = outcome })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrderProcessing(configuration);
        return services.BuildServiceProvider();
    }
}
