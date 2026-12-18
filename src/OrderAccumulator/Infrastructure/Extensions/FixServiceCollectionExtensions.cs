using OrderAccumulator.Infrastructure.Fix.Handlers;
using OrderAccumulator.Infrastructure.Fix.Sessions;
using OrderAccumulator.Infrastructure.Options;

namespace OrderAccumulator.Infrastructure.Extensions;

public static class FixServiceCollectionExtensions
{
    /// <summary>Registers the FIX acceptor session, validating the <c>Fix</c> section on start.</summary>
    public static IServiceCollection AddFixAcceptor(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FixSessionOptions>()
            .Bind(configuration.GetSection(FixSessionOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.AcceptHost), "Fix:AcceptHost is required.")
            .Validate(o => o.Port is >= 1 and <= 65535, "Fix:Port must be between 1 and 65535.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.SenderCompId), "Fix:SenderCompId is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.TargetCompId), "Fix:TargetCompId is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.FileStorePath), "Fix:FileStorePath is required.")
            .ValidateOnStart();
        services.AddSingleton<NewOrderSingleHandler>();
        services.AddSingleton<FixAcceptorApplication>();
        services.AddHostedService<FixAcceptorHostedService>();

        return services;
    }
}
