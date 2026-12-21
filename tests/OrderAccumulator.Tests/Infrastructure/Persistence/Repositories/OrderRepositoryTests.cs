using Microsoft.EntityFrameworkCore;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using OrderAccumulator.Infrastructure.Persistence.Repositories;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Infrastructure.Persistence.Repositories;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class OrderRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private string _connectionString = string.Empty;

    public async Task InitializeAsync() => _connectionString = await postgres.NewMigratedDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GivenMoreOrdersThanAPage_WhenListingPages_ThenEachHasItsOrdersNewestFirstWithTheTotal()
    {
        var orders = Enumerable.Range(0, 25).Select(i => TestOrders.Accepted(Start.AddSeconds(i))).ToArray();
        await SaveAsync(orders);
        var newestFirst = orders.Reverse().Select(order => order.ClOrdId).ToArray();

        var first = await ListAsync(new OrderFilter(Page: 1, PageSize: 10));
        var last = await ListAsync(new OrderFilter(Page: 3, PageSize: 10));
        var larger = await ListAsync(new OrderFilter(Page: 1, PageSize: 20));

        Assert.Equal(newestFirst[..10], first.Orders.Select(order => order.ClOrdId));
        Assert.Equal(newestFirst[20..], last.Orders.Select(order => order.ClOrdId));
        Assert.Equal(newestFirst[..20], larger.Orders.Select(order => order.ClOrdId));
        Assert.All([first, last, larger], page => Assert.Equal(25, page.TotalCount));
    }

    [Fact]
    public async Task GivenPagePastTheLast_WhenListing_ThenHasNoOrdersButKeepsTheTotal()
    {
        await SaveAsync(TestOrders.Accepted(Start), TestOrders.Accepted(Start.AddSeconds(1)));

        var page = await ListAsync(new OrderFilter(Page: 2, PageSize: 10));
        var far = await ListAsync(new OrderFilter(Page: int.MaxValue, PageSize: 50));

        Assert.Empty(page.Orders);
        Assert.Empty(far.Orders);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, far.TotalCount);
    }

    [Fact]
    public async Task GivenNoOrders_WhenListing_ThenIsEmptyWithZeroTotal()
    {
        var page = await ListAsync(new OrderFilter());

        Assert.Empty(page.Orders);
        Assert.Equal(0, page.TotalCount);
    }

    [Theory]
    [InlineData(SortDirection.Descending)]
    [InlineData(SortDirection.Ascending)]
    public async Task GivenOrdersProcessedAtTheSameMoment_WhenWalkingAllPages_ThenEachOrderAppearsOnce(
        SortDirection direction)
    {
        var orders = Enumerable.Range(0, 25).Select(_ => TestOrders.Accepted(Start)).ToArray();
        await SaveAsync(orders);

        var walked = await WalkAsync(direction);
        var reverse = await WalkAsync(direction == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending);

        Assert.Equal(orders.Select(order => order.ClOrdId).Order(), walked.Order());
        Assert.Equal(25, walked.Distinct().Count());
        // The tie is broken by the same key in both directions.
        Assert.Equal(Enumerable.Reverse(reverse), walked);
    }

    [Theory]
    [InlineData(OrderSortField.ProcessedAt, SortDirection.Descending, new[] { 3, 2, 1, 0 })]
    [InlineData(OrderSortField.ProcessedAt, SortDirection.Ascending, new[] { 0, 1, 2, 3 })]
    [InlineData(OrderSortField.Quantity, SortDirection.Descending, new[] { 2, 0, 1, 3 })]
    [InlineData(OrderSortField.Quantity, SortDirection.Ascending, new[] { 3, 1, 0, 2 })]
    [InlineData(OrderSortField.Price, SortDirection.Descending, new[] { 1, 0, 2, 3 })]
    [InlineData(OrderSortField.Price, SortDirection.Ascending, new[] { 3, 2, 0, 1 })]
    [InlineData(OrderSortField.TotalValue, SortDirection.Descending, new[] { 1, 2, 0, 3 })]
    [InlineData(OrderSortField.TotalValue, SortDirection.Ascending, new[] { 3, 0, 2, 1 })]
    public async Task GivenOrdersWithDifferentValues_WhenSorting_ThenFollowsTheFieldAndDirection(
        OrderSortField sortBy, SortDirection direction, int[] expected)
    {
        Order[] orders =
        [
            // Quantities from 1,000 on exceed the price column type, so the total must not be computed in it.
            TestOrders.Accepted(Start, quantity: 3_000, price: 1.00m), // total 3.000,00
            TestOrders.Accepted(Start.AddSeconds(1), quantity: 1_000, price: 5.00m), // total 5.000,00
            TestOrders.Accepted(Start.AddSeconds(2), quantity: Order.MaxQuantity, price: 0.04m), // total 3.999,96
            TestOrders.Accepted(Start.AddSeconds(3), quantity: 400, price: 0.01m), // total 4,00
        ];
        await SaveAsync(orders);

        var page = await ListAsync(new OrderFilter(SortBy: sortBy, SortDirection: direction));

        Assert.Equal(expected.Select(i => orders[i].ClOrdId), page.Orders.Select(order => order.ClOrdId));
    }

    [Theory]
    [InlineData(Symbol.PETR4, null, null, 3)]
    [InlineData(null, OrderSide.Sell, null, 3)]
    [InlineData(null, null, OrderStatus.Rejected, 2)]
    [InlineData(Symbol.PETR4, OrderSide.Buy, null, 2)]
    [InlineData(Symbol.PETR4, OrderSide.Buy, OrderStatus.Rejected, 1)]
    [InlineData(Symbol.VIIA4, null, OrderStatus.Rejected, 0)]
    [InlineData(null, null, null, 6)]
    public async Task GivenFilters_WhenListing_ThenOnlyMatchingOrdersAreListedAndCounted(
        Symbol? symbol, OrderSide? side, OrderStatus? status, int expected)
    {
        await SaveAsync(
            TestOrders.Accepted(Start, Symbol.PETR4, OrderSide.Buy),
            TestOrders.Accepted(Start.AddSeconds(1), Symbol.PETR4, OrderSide.Sell),
            TestOrders.Rejected(Start.AddSeconds(2), Symbol.PETR4, OrderSide.Buy),
            TestOrders.Accepted(Start.AddSeconds(3), Symbol.VALE3, OrderSide.Buy),
            TestOrders.Rejected(Start.AddSeconds(4), Symbol.VALE3, OrderSide.Sell),
            TestOrders.Accepted(Start.AddSeconds(5), Symbol.VIIA4, OrderSide.Sell));

        var page = await ListAsync(new OrderFilter(symbol, side, status));

        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(expected, page.Orders.Count);
        Assert.All(page.Orders, order =>
        {
            Assert.True(symbol is null || order.Symbol == symbol);
            Assert.True(side is null || order.Side == side);
            Assert.True(status is null || order.Status == status);
        });
    }

    [Fact]
    public async Task GivenSavedOrders_WhenListing_ThenReadsEveryValueBackUnchanged()
    {
        var rejected = TestOrders.Rejected(Start, Symbol.VALE3, OrderSide.Sell, Order.MaxQuantity, Order.MaxPrice);
        await SaveAsync(rejected);

        var read = Assert.Single((await ListAsync(new OrderFilter())).Orders);

        Assert.Equal(
            (rejected.Id, rejected.ClOrdId, Symbol.VALE3, OrderSide.Sell, Order.MaxQuantity, Order.MaxPrice,
                99_998_000.01m, 0m, OrderStatus.Rejected, RejectionReason.ExposureLimitExceeded,
                TestOrders.SubmittedAt, Start),
            (read.Id, read.ClOrdId, read.Symbol, read.Side, read.Quantity, read.Price, read.TotalValue,
                read.ExposureImpact, read.Status, read.RejectionReason, read.SubmittedAt, read.ProcessedAt));
    }

    [Fact]
    public async Task GivenUncommittedOrderHoldingTheLock_WhenListing_ThenListsTheCommittedOrdersWithoutWaiting()
    {
        await SaveAsync(TestOrders.Accepted(Start));
        await using var writing = CreateContext();
        await using var reading = CreateContext();
        reading.Database.SetCommandTimeout(1);
        var order = TestOrders.Create();
        await using var transaction = await writing.Database.BeginTransactionAsync();
        new FinancialExposureRepository(writing).GetForUpdate(order.Symbol).Process(order, Start.AddSeconds(1));
        new OrderRepository(writing).Add(order);
        await writing.SaveChangesAsync();

        var during = await new OrderRepository(reading).ListPageAsync(new OrderFilter(), CancellationToken.None);
        await transaction.CommitAsync();
        var after = await new OrderRepository(reading).ListPageAsync(new OrderFilter(), CancellationToken.None);

        Assert.Equal(1, during.TotalCount);
        Assert.DoesNotContain(during.Orders, read => read.ClOrdId == order.ClOrdId);
        Assert.Equal(2, after.TotalCount);
        Assert.Equal(order.ClOrdId, after.Orders[0].ClOrdId);
        Assert.Empty(reading.ChangeTracker.Entries());
        Assert.Null(reading.Database.CurrentTransaction);
    }

    private async Task<List<Guid>> WalkAsync(SortDirection direction)
    {
        var walked = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var listed = await ListAsync(new OrderFilter(SortDirection: direction, Page: page, PageSize: 10));
            walked.AddRange(listed.Orders.Select(order => order.ClOrdId));
        }

        return walked;
    }

    private async Task SaveAsync(params Order[] orders)
    {
        await using var context = CreateContext();
        context.Orders.AddRange(orders);
        await context.SaveChangesAsync();
    }

    private async Task<OrderPage> ListAsync(OrderFilter filter)
    {
        await using var context = CreateContext();
        return await new OrderRepository(context).ListPageAsync(filter, CancellationToken.None);
    }

    private OrderAccumulatorDbContext CreateContext() => PostgresFixture.CreateContext(_connectionString);
}
