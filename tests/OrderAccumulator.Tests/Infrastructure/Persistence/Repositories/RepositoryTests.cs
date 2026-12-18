using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using OrderAccumulator.Infrastructure.Persistence.Repositories;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Infrastructure.Persistence.Repositories;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class RepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private string _connectionString = string.Empty;

    public async Task InitializeAsync() => _connectionString = await postgres.NewMigratedDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GivenAddedOrder_WhenNotSaved_ThenOtherContextsDoNotFindItUntilSaved()
    {
        await using var writing = CreateContext();
        await using var reading = CreateContext();
        var order = TestOrders.Create();
        (await writing.FinancialExposures.SingleAsync(e => e.Symbol == order.Symbol))
            .Process(order, DateTimeOffset.UtcNow);

        new OrderRepository(writing).Add(order);
        Assert.Null(new OrderRepository(reading).FindByClOrdId(order.ClOrdId));

        await writing.SaveChangesAsync();
        Assert.Equal(order.Id, new OrderRepository(reading).FindByClOrdId(order.ClOrdId)?.Id);
    }

    [Fact]
    public async Task GivenLockedExposure_WhenAnotherTransactionLocks_ThenOnlyTheSameSymbolWaits()
    {
        await using var first = CreateContext();
        await using var second = CreateContext();
        second.Database.SetCommandTimeout(1);
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await using var secondTransaction = await second.Database.BeginTransactionAsync();

        Assert.Equal(Symbol.PETR4, new FinancialExposureRepository(first).GetForUpdate(Symbol.PETR4).Symbol);

        Assert.Equal(Symbol.VALE3, new FinancialExposureRepository(second).GetForUpdate(Symbol.VALE3).Symbol);
        var exception = Assert.Throws<InvalidOperationException>(
            () => new FinancialExposureRepository(second).GetForUpdate(Symbol.PETR4));
        Assert.IsType<TimeoutException>(Assert.IsType<NpgsqlException>(exception.InnerException).InnerException);
    }

    [Fact]
    public async Task GivenNoTransaction_WhenLockingExposure_ThenThrows()
    {
        await using var context = CreateContext();

        var exception = Assert.Throws<InvalidOperationException>(
            () => new FinancialExposureRepository(context).GetForUpdate(Symbol.PETR4));

        Assert.Equal("Locking an exposure requires a transaction.", exception.Message);
    }

    [Fact]
    public async Task GivenRolledBackChanges_WhenCommittingAnotherTransaction_ThenTheyAreNotSaved()
    {
        await using var context = CreateContext();
        var unitOfWork = new UnitOfWork(context);
        var exposures = new FinancialExposureRepository(context);
        var order = TestOrders.Create();
        unitOfWork.Begin();
        exposures.GetForUpdate(order.Symbol).Process(order, DateTimeOffset.UtcNow);
        new OrderRepository(context).Add(order);

        unitOfWork.Rollback();
        unitOfWork.Begin();
        Assert.Equal(0m, exposures.GetForUpdate(order.Symbol).CurrentExposure);
        Assert.True(unitOfWork.TryCommit());

        await using var reading = CreateContext();
        Assert.Empty(await reading.Orders.ToListAsync());
        Assert.All(await reading.FinancialExposures.ToListAsync(), e => Assert.Equal(0m, e.CurrentExposure));
    }

    private OrderAccumulatorDbContext CreateContext() => PostgresFixture.CreateContext(_connectionString);
}
