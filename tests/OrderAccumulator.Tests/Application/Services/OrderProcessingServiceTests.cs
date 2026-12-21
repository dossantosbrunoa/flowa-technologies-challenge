using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Extensions;
using OrderAccumulator.Infrastructure.Persistence.Repositories;
using OrderAccumulator.Tests.Domain.Orders;
using OrderAccumulator.Tests.Infrastructure.Persistence;
using static OrderAccumulator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderAccumulator.Tests.Application.Services;

/// <summary>Uses a real PostgreSQL: atomicity, locking and uniqueness are what is being tested.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class OrderProcessingServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        _connectionString = await postgres.NewMigratedDatabaseAsync();
        _provider = BuildProvider();
    }

    public Task DisposeAsync() => _provider.DisposeAsync().AsTask();

    [Fact]
    public async Task GivenOrderWithinTheLimit_WhenProcessing_ThenDecisionAndExposureAreSaved()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var order = TestOrders.Create(side: OrderSide.Sell, quantity: 100, price: 35.50m);

        var result = Process(order);

        Assert.Equal(OrderProcessingResult.Accepted(order.Id), result);
        Assert.Equal(-3_550m, await ReadExposureAsync());
        var saved = Assert.Single(await ReadOrdersAsync());
        Assert.Equal(order.Id, saved.Id);
        Assert.Equal(order.ClOrdId, saved.ClOrdId);
        Assert.Equal(OrderStatus.Accepted, saved.Status);
        Assert.InRange(saved.ProcessedAt!.Value, before, DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task GivenExposureNearTheLimit_WhenExceeded_ThenRejectionIsSavedAndExposureIsPreserved()
    {
        FillThreeLargeOrders();

        var order = Large();
        var result = Process(order);

        Assert.Equal(OrderProcessingResult.Rejected(order.Id, RejectionReason.ExposureLimitExceeded), result);
        Assert.Equal(90_000_000m, await ReadExposureAsync());
        var rejected = Assert.Single(await ReadOrdersAsync(), saved => saved.Status == OrderStatus.Rejected);
        Assert.Equal(RejectionReason.ExposureLimitExceeded, rejected.RejectionReason);
    }

    [Fact]
    public async Task GivenAnotherProvider_WhenProcessing_ThenItContinuesFromTheSavedExposure()
    {
        FillThreeLargeOrders();

        await using var restarted = BuildProvider();

        Assert.Equal(OrderProcessingOutcome.Rejected, Process(Large(), restarted).Outcome);
        Assert.Equal(90_000_000m, await ReadExposureAsync());
    }

    [Fact]
    public async Task GivenConcurrentOrdersForOneSymbol_WhenProcessing_ThenTheLimitIsNeverExceeded()
    {
        var results = await ProcessConcurrentlyAsync(Enumerable.Range(0, 20).Select(_ => Large()));

        Assert.Equal(3, results.Count(result => result.Outcome == OrderProcessingOutcome.Accepted));
        Assert.Equal(17, results.Count(result => result.Outcome == OrderProcessingOutcome.Rejected));
        Assert.Equal(90_000_000m, await ReadExposureAsync());
        Assert.Equal(20, (await ReadOrdersAsync()).Count);
    }

    [Fact]
    public async Task GivenLockedSymbol_WhenProcessingAnotherSymbol_ThenItDoesNotWait()
    {
        await using var context = PostgresFixture.CreateContext(_connectionString);
        await using var transaction = await context.Database.BeginTransactionAsync();
        new FinancialExposureRepository(context).GetForUpdate(Symbol.PETR4);

        Assert.Equal(OrderProcessingOutcome.Accepted, Process(TestOrders.Create(Symbol.VALE3)).Outcome);

        Assert.Equal(3_550m, await ReadExposureAsync(Symbol.VALE3));
        Assert.Equal(0m, await ReadExposureAsync());
    }

    [Fact]
    public async Task GivenAcceptedOrder_WhenReceivedAgain_ThenItIsAcceptedAndCountedOnce()
    {
        var id = Guid.NewGuid();
        var first = Process(TestOrders.Create(clOrdId: id));

        var repeated = Process(TestOrders.Create(clOrdId: id));

        Assert.Equal(OrderProcessingOutcome.Accepted, repeated.Outcome);
        // Including the OrderID, although each message received creates its own order.
        Assert.Equal(first, repeated);
        Assert.Equal(3_550m, await ReadExposureAsync());
        Assert.Single(await ReadOrdersAsync());
    }

    [Fact]
    public async Task GivenRejectedOrder_WhenReceivedAgainWithRoomForIt_ThenTheRejectionIsRepeated()
    {
        FillThreeLargeOrders();
        var id = Guid.NewGuid();
        var first = Process(Large(id));
        Assert.Equal(OrderProcessingOutcome.Rejected, first.Outcome);
        Process(Large(side: OrderSide.Sell));

        Assert.Equal(first, Process(Large(id)));

        Assert.Equal(60_000_000m, await ReadExposureAsync());
    }

    [Fact]
    public async Task GivenSameOrderConcurrently_WhenProcessing_ThenEveryAnswerIsTheSameAndItIsCountedOnce()
    {
        var id = Guid.NewGuid();

        var results = await ProcessConcurrentlyAsync(Enumerable.Range(0, 10).Select(_ => Large(id)));

        Assert.Equal(30_000_000m, await ReadExposureAsync());
        var saved = Assert.Single(await ReadOrdersAsync());
        Assert.All(results, result => Assert.Equal(OrderProcessingResult.Accepted(saved.Id), result));
    }

    [Theory]
    [InlineData(Symbol.VALE3, OrderSide.Buy, 100)]
    [InlineData(Symbol.PETR4, OrderSide.Sell, 100)]
    [InlineData(Symbol.PETR4, OrderSide.Buy, 101)]
    public async Task GivenProcessedOrder_WhenItsClOrdIdArrivesWithOtherTerms_ThenItIsAConflictAndNothingChanges(
        Symbol symbol, OrderSide side, int quantity)
    {
        var id = Guid.NewGuid();
        Process(TestOrders.Create(clOrdId: id));

        var result = Process(TestOrders.Create(symbol, side, quantity, clOrdId: id));

        Assert.Equal(OrderProcessingResult.IdentityConflict, result);
        Assert.Equal(3_550m, await ReadExposureAsync());
        Assert.Equal(0m, await ReadExposureAsync(Symbol.VALE3));
        Assert.Single(await ReadOrdersAsync());
    }

    [Fact]
    public async Task GivenSameClOrdIdBeingSavedForAnotherSymbol_WhenProcessing_ThenUniqueIndexTurnsItIntoAConflict()
    {
        var id = Guid.NewGuid();
        var other = TestOrders.Create(Symbol.VALE3, clOrdId: id);
        await using var context = PostgresFixture.CreateContext(_connectionString);
        await using var transaction = await context.Database.BeginTransactionAsync();
        (await context.FinancialExposures.SingleAsync(e => e.Symbol == Symbol.VALE3))
            .Process(other, DateTimeOffset.UtcNow);
        context.Orders.Add(other);
        await context.SaveChangesAsync();

        // Invisible to both checks, the other order is only noticed by the insert, which waits for its commit.
        var processing = Task.Run(() => Process(TestOrders.Create(clOrdId: id)));
        Assert.True(await WaitUntilAsync(IsAnySessionWaiting), "The insert did not wait.");
        await transaction.CommitAsync();

        Assert.Equal(OrderProcessingResult.IdentityConflict, await processing);
        Assert.Equal(0m, await ReadExposureAsync());
        Assert.Equal(3_550m, await ReadExposureAsync(Symbol.VALE3));
        Assert.Equal(Symbol.VALE3, Assert.Single(await ReadOrdersAsync()).Symbol);
    }

    [Fact]
    public async Task GivenOrderInsertFails_WhenProcessing_ThenExposureIsRolledBackAndLaterOrdersWork()
    {
        await using (var context = PostgresFixture.CreateContext(_connectionString))
        {
            await context.Database.ExecuteSqlAsync(
                $"""ALTER TABLE "Orders" ADD CONSTRAINT "CK_Test_Failure" CHECK ("Quantity" <> 777)""");
        }

        Assert.Throws<DbUpdateException>(() => Process(TestOrders.Create(quantity: 777)));

        Assert.Equal(0m, await ReadExposureAsync());
        Assert.Empty(await ReadOrdersAsync());
        Assert.Equal(OrderProcessingOutcome.Accepted, Process(TestOrders.Create()).Outcome);
        Assert.Equal(3_550m, await ReadExposureAsync());
    }

    /// <summary>An order of 30,000,000: only three fit within the limit.</summary>
    private static Order Large(Guid? clOrdId = null, OrderSide side = OrderSide.Buy) =>
        TestOrders.Create(side: side, quantity: 50_000, price: 600m, clOrdId: clOrdId);

    private void FillThreeLargeOrders()
    {
        for (var i = 0; i < 3; i++)
            Assert.Equal(OrderProcessingOutcome.Accepted, Process(Large()).Outcome);
    }

    /// <summary>Processes the order in its own scope, as the FIX handler does.</summary>
    private OrderProcessingResult Process(Order order, ServiceProvider? provider = null)
    {
        using var scope = (provider ?? _provider).CreateScope();
        return scope.ServiceProvider.GetRequiredService<IOrderProcessingService>().Process(order);
    }

    private async Task<OrderProcessingResult[]> ProcessConcurrentlyAsync(IEnumerable<Order> orders)
    {
        var batch = orders.ToArray();
        using var start = new Barrier(batch.Length);
        // Dedicated threads: the calls block, and the thread pool would start them little by little.
        return await Task.WhenAll(batch.Select(order => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                return Process(order);
            },
            TaskCreationOptions.LongRunning)));
    }

    /// <summary>
    /// Uses its own connection: within a transaction, PostgreSQL keeps returning the activity first read.
    /// </summary>
    private bool IsAnySessionWaiting()
    {
        using var context = PostgresFixture.CreateContext(_connectionString);
        return context.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity
            WHERE datname = current_database() AND wait_event_type = 'Lock'
            """).Single() > 0;
    }

    private async Task<decimal> ReadExposureAsync(Symbol symbol = Symbol.PETR4)
    {
        await using var context = PostgresFixture.CreateContext(_connectionString);
        return (await context.FinancialExposures.SingleAsync(exposure => exposure.Symbol == symbol)).CurrentExposure;
    }

    private async Task<List<Order>> ReadOrdersAsync()
    {
        await using var context = PostgresFixture.CreateContext(_connectionString);
        return await context.Orders.ToListAsync();
    }

    private ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = _connectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrderProcessing().AddPersistence(configuration);
        return services.BuildServiceProvider(validateScopes: true);
    }
}
