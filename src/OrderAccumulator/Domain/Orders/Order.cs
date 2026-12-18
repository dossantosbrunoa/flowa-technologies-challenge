namespace OrderAccumulator.Domain.Orders;

/// <summary>A limit order received for processing. <paramref name="Id"/> is assigned by the sender.</summary>
public sealed record Order(string Id, Symbol Symbol, OrderSide Side, int Quantity, decimal Price);
