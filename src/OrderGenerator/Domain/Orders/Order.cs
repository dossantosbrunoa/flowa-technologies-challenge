namespace OrderGenerator.Domain.Orders;

/// <summary>A new order to be submitted. Input limits are validated at the HTTP boundary.</summary>
public sealed record Order(Guid Id, Symbol Symbol, OrderSide Side, int Quantity, decimal Price);
