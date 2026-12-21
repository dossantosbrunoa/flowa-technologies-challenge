using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Services.Interfaces;

internal sealed class StubOrderProcessingService(Func<Order, OrderProcessingResult> process) : IOrderProcessingService
{
    public OrderProcessingResult Process(Order order) => process(order);
}
