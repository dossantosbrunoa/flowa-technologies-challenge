using System.ComponentModel.DataAnnotations;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Controllers.Contracts;

/// <summary>
/// Properties are nullable so that a missing or null field reaches model validation and is reported
/// as "required" for that field, instead of failing deserialization of the whole body.
/// </summary>
public sealed class CreateOrderRequest
{
    [Required(ErrorMessage = "Symbol is required.")]
    public Symbol? Symbol { get; init; }

    [Required(ErrorMessage = "Side is required.")]
    public OrderSide? Side { get; init; }

    [Required(ErrorMessage = "Quantity is required.")]
    [Range(1, 99_999, ErrorMessage = "Quantity must be an integer between 1 and 99999.")]
    public int? Quantity { get; init; }

    [Required(ErrorMessage = "Price is required.")]
    [Range(typeof(decimal), "0.01", "999.99",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Price must be between 0.01 and 999.99.")]
    [CentPrecision(ErrorMessage = "Price must be a multiple of 0.01.")]
    public decimal? Price { get; init; }
}
