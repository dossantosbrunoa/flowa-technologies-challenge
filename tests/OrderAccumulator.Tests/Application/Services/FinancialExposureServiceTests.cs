using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Tests.Application.Repositories;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Services;

public class FinancialExposureServiceTests
{
    [Fact]
    public async Task GivenSavedExposures_WhenListing_ThenKeepsTheirOrderAndAddsLimitAndUtilization()
    {
        var sold = new FinancialExposure(Symbol.PETR4, DateTimeOffset.UnixEpoch);
        sold.Process(TestOrders.Create(side: OrderSide.Sell, quantity: 1_000, price: 35.50m), DateTimeOffset.UnixEpoch);
        var service = new FinancialExposureService(new StubFinancialExposureRepository(
            new FinancialExposure(Symbol.VIIA4, DateTimeOffset.UnixEpoch),
            sold,
            new FinancialExposure(Symbol.VALE3, DateTimeOffset.UnixEpoch)));

        var result = await service.ListAsync(CancellationToken.None);

        Assert.Equal(
            [
                new FinancialExposureResult(Symbol.VIIA4, 0m, 100_000_000m, 0m),
                new FinancialExposureResult(Symbol.PETR4, -35_500m, 100_000_000m, 0.0355m),
                new FinancialExposureResult(Symbol.VALE3, 0m, 100_000_000m, 0m),
            ],
            result);
    }
}
