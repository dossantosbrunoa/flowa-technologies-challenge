using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Infrastructure.Extensions;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;

namespace OrderAccumulator.Tests.Infrastructure.Extensions;

public class FixServiceCollectionExtensionsTests
{
    private static readonly Dictionary<string, string?> ValidSettings = new()
    {
        ["Fix:AcceptHost"] = "127.0.0.1",
        ["Fix:Port"] = "9878",
        ["Fix:SenderCompId"] = "ORDER_ACCUMULATOR",
        ["Fix:TargetCompId"] = "ORDER_GENERATOR",
        ["Fix:FileStorePath"] = "some-directory",
    };

    [Fact]
    public void GivenValidConfiguration_WhenValidatedOnStart_ThenAcceptorIsRegistered()
    {
        using var provider = BuildProvider(ValidSettings);

        provider.GetRequiredService<IStartupValidator>().Validate();

        Assert.Contains(provider.GetServices<IHostedService>(), service => service is FixAcceptorHostedService);
        Assert.Equal(9878, provider.GetRequiredService<IOptions<FixSessionOptions>>().Value.Port);
    }

    [Theory]
    [InlineData("Fix:AcceptHost", " ", "Fix:AcceptHost is required.")]
    [InlineData("Fix:Port", "0", "Fix:Port must be between 1 and 65535.")]
    [InlineData("Fix:Port", "65536", "Fix:Port must be between 1 and 65535.")]
    [InlineData("Fix:SenderCompId", "", "Fix:SenderCompId is required.")]
    [InlineData("Fix:TargetCompId", "", "Fix:TargetCompId is required.")]
    [InlineData("Fix:FileStorePath", "", "Fix:FileStorePath is required.")]
    public void GivenInvalidSetting_WhenValidatedOnStart_ThenValidationFailsWithKeyMessage(
        string key, string value, string expectedMessage)
    {
        var settings = new Dictionary<string, string?>(ValidSettings) { [key] = value };
        using var provider = BuildProvider(settings);

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Equal([expectedMessage], exception.Failures);
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrderProcessing();
        services.AddFixAcceptor(configuration);
        return services.BuildServiceProvider();
    }
}
