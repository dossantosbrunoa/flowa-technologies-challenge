using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Domain.Exposures;

/// <summary>
/// Financial exposure of a symbol: accepted buys minus accepted sells, each counted in full
/// (price times quantity). Its absolute value never exceeds <see cref="Limit"/>.
/// </summary>
public sealed class FinancialExposure
{
    public const decimal Limit = 100_000_000m;

    /// <summary>Starts with no exposure.</summary>
    public FinancialExposure(Symbol symbol, DateTimeOffset updatedAt)
    {
        Symbol = symbol;
        UpdatedAt = updatedAt;
    }

    public Symbol Symbol { get; }

    public decimal CurrentExposure { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Share of the limit in use, from 0 to 100, whatever the direction. Not rounded.</summary>
    public decimal UtilizationPercentage => 100m * Math.Abs(CurrentExposure) / Limit;

    /// <summary>
    /// Decides on the order and records the decision in it. Only an accepted order changes the exposure.
    /// </summary>
    public void Process(Order order, DateTimeOffset processedAt)
    {
        if (order.Symbol != Symbol)
            throw new ArgumentException($"The order is for {order.Symbol}, not {Symbol}.", nameof(order));

        var value = order.Price * order.Quantity;
        var projected = order.Side == OrderSide.Buy ? CurrentExposure + value : CurrentExposure - value;
        if (Math.Abs(projected) > Limit)
        {
            order.Reject(RejectionReason.ExposureLimitExceeded, processedAt);
            return;
        }

        // First, as it refuses an order that was already processed.
        order.Accept(processedAt);
        CurrentExposure = projected;
        UpdatedAt = processedAt;
    }
}
