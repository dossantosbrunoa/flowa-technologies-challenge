namespace OrderAccumulator.Infrastructure.Options;

/// <summary>PostgreSQL settings bound from the "Database" configuration section.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string ConnectionString { get; set; } = string.Empty;
}
