using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Services;

/// <summary>Decides whether a received order is accepted.</summary>
public interface IOrderProcessingService
{
    OrderProcessingResult Process(Order order);
}
