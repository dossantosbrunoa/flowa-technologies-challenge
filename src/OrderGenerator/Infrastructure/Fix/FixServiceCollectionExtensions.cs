namespace OrderGenerator.Infrastructure.Fix;

public static class FixServiceCollectionExtensions
{
    /// <summary>Registers the FIX initiator session, validating the <c>Fix</c> section on start.</summary>
    public static IServiceCollection AddFixInitiator(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FixSessionOptions>()
            .Bind(configuration.GetSection(FixSessionOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Host), "Fix:Host is required.")
            .Validate(o => o.Port is >= 1 and <= 65535, "Fix:Port must be between 1 and 65535.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.SenderCompId), "Fix:SenderCompId is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.TargetCompId), "Fix:TargetCompId is required.")
            .Validate(o => o.HeartbeatIntervalSeconds >= 1, "Fix:HeartbeatIntervalSeconds must be at least 1.")
            .Validate(o => o.ReconnectIntervalSeconds >= 1, "Fix:ReconnectIntervalSeconds must be at least 1.")
            .ValidateOnStart();
        services.AddSingleton<FixSessionState>();
        services.AddSingleton<FixInitiatorApplication>();
        services.AddHostedService<FixInitiatorHostedService>();

        return services;
    }
}
