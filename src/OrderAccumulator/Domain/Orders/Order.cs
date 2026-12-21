using System.Diagnostics.CodeAnalysis;

namespace OrderAccumulator.Domain.Orders;

/// <summary>
/// A valid limit order and, once processed, the financial decision on it. <see cref="Id"/> is assigned
/// here; <see cref="ClOrdId"/>, by the sender, who uses it to recognize the answer.
/// </summary>
public sealed class Order
{
    public const int MinQuantity = 1;
    public const int MaxQuantity = 99_999;
    public const decimal MinPrice = 0.01m;
    public const decimal MaxPrice = 999.99m;
    public const decimal PriceIncrement = 0.01m;

    private Order(
        Guid id, Guid clOrdId, Symbol symbol, OrderSide side, int quantity, decimal price, DateTimeOffset submittedAt)
    {
        Id = id;
        ClOrdId = clOrdId;
        Symbol = symbol;
        Side = side;
        Quantity = quantity;
        Price = price;
        SubmittedAt = submittedAt;
    }

    public Guid Id { get; }

    public Guid ClOrdId { get; }

    public Symbol Symbol { get; }

    public OrderSide Side { get; }

    public int Quantity { get; }

    public decimal Price { get; }

    public DateTimeOffset SubmittedAt { get; }

    /// <summary>Null until the order is processed.</summary>
    public OrderStatus? Status { get; private set; }

    /// <summary>Set only when the order is rejected.</summary>
    public RejectionReason? RejectionReason { get; private set; }

    /// <summary>Null until the order is processed.</summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>Price × quantity, whatever the decision.</summary>
    public decimal TotalValue => Price * Quantity;

    /// <summary>
    /// How much the order changed the exposure of its symbol: the total value, positive for an accepted buy and
    /// negative for an accepted sell; zero while unprocessed or when rejected.
    /// </summary>
    public decimal ExposureImpact => Status == OrderStatus.Accepted
        ? Side == OrderSide.Buy ? TotalValue : -TotalValue
        : 0m;

    /// <summary>
    /// Creates an order with a new identifier. Returns false, with the first reason found, when the values break a
    /// business restriction.
    /// </summary>
    public static bool TryCreate(
        Guid clOrdId,
        Symbol symbol,
        OrderSide side,
        int quantity,
        decimal price,
        DateTimeOffset submittedAt,
        [NotNullWhen(true)] out Order? order,
        [NotNullWhen(false)] out InvalidOrderReason? invalidReason)
    {
        invalidReason = Validate(clOrdId, symbol, side, quantity, price);
        order = invalidReason is null
            ? new Order(Guid.NewGuid(), clOrdId, symbol, side, quantity, price, submittedAt)
            : null;
        return order is not null;
    }

    /// <summary>
    /// Whether both orders ask for the same thing. A ClOrdID received again with other terms is a
    /// conflict, not a repetition.
    /// </summary>
    public bool HasSameTerms(Order other) =>
        Symbol == other.Symbol && Side == other.Side && Quantity == other.Quantity && Price == other.Price;

    internal void Accept(DateTimeOffset processedAt) => Decide(OrderStatus.Accepted, reason: null, processedAt);

    internal void Reject(RejectionReason reason, DateTimeOffset processedAt) =>
        Decide(OrderStatus.Rejected, reason, processedAt);

    private void Decide(OrderStatus status, RejectionReason? reason, DateTimeOffset processedAt)
    {
        if (Status is not null)
            throw new InvalidOperationException($"Order {Id} was already processed.");

        Status = status;
        RejectionReason = reason;
        ProcessedAt = processedAt;
    }

    private static InvalidOrderReason? Validate(
        Guid clOrdId, Symbol symbol, OrderSide side, int quantity, decimal price)
    {
        if (clOrdId == Guid.Empty)
            return InvalidOrderReason.ClOrdId;
        if (!Enum.IsDefined(symbol))
            return InvalidOrderReason.Symbol;
        if (!Enum.IsDefined(side))
            return InvalidOrderReason.Side;
        if (quantity is < MinQuantity or > MaxQuantity)
            return InvalidOrderReason.Quantity;
        if (price is < MinPrice or > MaxPrice || price % PriceIncrement != 0)
            return InvalidOrderReason.Price;

        return null;
    }
}
