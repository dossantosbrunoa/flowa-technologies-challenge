using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Tests.Application.Repositories;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Application.Services;

public class OrderHistoryServiceTests
{
    private static readonly DateTimeOffset ProcessedAt = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GivenProcessedOrders_WhenListing_ThenMapsEachOrderInTheRepositoryOrder()
    {
        var sold = TestOrders.Accepted(ProcessedAt, side: OrderSide.Sell, quantity: 1_000, price: 35.50m);
        var rejected = TestOrders.Rejected(ProcessedAt.AddSeconds(-1), Symbol.VALE3, quantity: 200, price: 60.10m);
        var filter = new OrderFilter(Symbol.PETR4, OrderSide.Sell, OrderStatus.Accepted, OrderSortField.Price,
            SortDirection.Ascending, Page: 2, PageSize: 20);
        var repository = new StubOrderRepository(new OrderPage([sold, rejected], TotalCount: 22));

        var result = await new OrderHistoryService(repository).ListAsync(filter, CancellationToken.None);

        Assert.Equal([filter], repository.Received);
        Assert.Equal((2, 20, 22, 2), (result.Page, result.PageSize, result.TotalCount, result.TotalPages));
        Assert.Equal(
            [
                new OrderHistoryItemResult(sold.ClOrdId, Symbol.PETR4, OrderSide.Sell, 1_000, 35.50m, 35_500m,
                    -35_500m, OrderStatus.Accepted, null, TestOrders.SubmittedAt, ProcessedAt),
                new OrderHistoryItemResult(rejected.ClOrdId, Symbol.VALE3, OrderSide.Buy, 200, 60.10m, 12_020m,
                    0m, OrderStatus.Rejected, RejectionReason.ExposureLimitExceeded, TestOrders.SubmittedAt,
                    ProcessedAt.AddSeconds(-1)),
            ],
            result.Items);
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(1, 10, 1)]
    [InlineData(10, 10, 1)]
    [InlineData(11, 10, 2)]
    [InlineData(100, 50, 2)]
    [InlineData(101, 50, 3)]
    public async Task GivenTotalCount_WhenListing_ThenTotalPagesRoundsUp(int totalCount, int pageSize, int expected)
    {
        var service = new OrderHistoryService(new StubOrderRepository(new OrderPage([], totalCount)));

        var result = await service.ListAsync(new OrderFilter(PageSize: pageSize), CancellationToken.None);

        Assert.Equal(expected, result.TotalPages);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 15)]
    [InlineData(1, 0)]
    public async Task GivenInvalidPage_WhenListing_ThenThrowsWithoutReading(int page, int pageSize)
    {
        var repository = new StubOrderRepository(new OrderPage([], 0));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new OrderHistoryService(repository).ListAsync(new OrderFilter(Page: page, PageSize: pageSize), CancellationToken.None));

        Assert.Empty(repository.Received);
    }

    [Fact]
    public void GivenNoChoices_WhenCreatingFilter_ThenListsEverythingNewestFirstTenPerPage() =>
        Assert.Equal(
            new OrderFilter(null, null, null, OrderSortField.ProcessedAt, SortDirection.Descending, 1, 10),
            new OrderFilter());
}
