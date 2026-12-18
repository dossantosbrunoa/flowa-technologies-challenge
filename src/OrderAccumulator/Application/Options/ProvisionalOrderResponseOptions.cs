namespace OrderAccumulator.Application.Options;

public enum ProvisionalOutcome
{
    Accepted,
    Rejected,
}

/// <summary>Configures the fixed answer given while the exposure rule is not implemented.</summary>
public sealed class ProvisionalOrderResponseOptions
{
    public const string SectionName = "ProvisionalOrderResponse";

    /// <summary>Answer given to every order. Orders are rejected when it is not configured.</summary>
    public ProvisionalOutcome? Outcome { get; set; }
}
