using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Services.Interfaces;

/// <summary>
/// Decides whether a received order is accepted and saves the decision together with the exposure. An
/// order received again gets the saved decision. Requires a dependency scope for each order.
/// </summary>
public interface IOrderProcessingService
{
    OrderProcessingResult Process(Order order);
}
