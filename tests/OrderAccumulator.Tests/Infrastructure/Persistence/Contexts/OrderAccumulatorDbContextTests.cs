using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Persistence.Contexts;
using OrderAccumulator.Tests.Domain.Orders;

namespace OrderAccumulator.Tests.Infrastructure.Persistence.Contexts;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class OrderAccumulatorDbContextTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset ProcessedAt = new(2026, 12, 17, 14, 30, 1, 250, TimeSpan.Zero);

    private string _connectionString = string.Empty;

    public async Task InitializeAsync() => _connectionString = await postgres.NewMigratedDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GivenMigratedDatabase_WhenReadingOrderIndexes_ThenTheyMatchTheApprovedModel()
    {
        await using var context = CreateContext();

        var indexes = await context.Database.SqlQuery<string>($"""
            SELECT indexdef AS "Value" FROM pg_indexes WHERE tablename = 'Orders' ORDER BY indexname
            """).ToListAsync();

        Assert.Equal(
            [
                """CREATE UNIQUE INDEX "IX_Orders_ClOrdId" ON public."Orders" USING btree ("ClOrdId")""",
                """CREATE INDEX "IX_Orders_ProcessedAt_Id" ON public."Orders" USING btree ("ProcessedAt", "Id")""",
                """CREATE INDEX "IX_Orders_Symbol" ON public."Orders" USING btree ("Symbol")""",
                """CREATE UNIQUE INDEX "PK_Orders" ON public."Orders" USING btree ("Id")""",
            ],
            indexes);
    }

    [Fact]
    public async Task GivenMigratedDatabase_WhenReadingColumns_ThenTheyMatchTheApprovedModel()
    {
        await using var context = CreateContext();

        var columns = await context.Database.SqlQuery<string>($"""
            SELECT concat_ws(' ', table_name || '.' || column_name, data_type,
                coalesce(character_maximum_length::text, numeric_precision || ',' || numeric_scale),
                CASE is_nullable WHEN 'YES' THEN 'null' ELSE 'not null' END) AS "Value"
            FROM information_schema.columns
            WHERE table_name IN ('FinancialExposures', 'Orders')
            """).ToListAsync();

        Assert.Equal(
            [
                "FinancialExposures.CurrentExposure numeric 11,2 not null",
                "FinancialExposures.Symbol character varying 5 not null",
                "FinancialExposures.UpdatedAt timestamp with time zone not null",
                "Orders.ClOrdId uuid not null",
                "Orders.Id uuid not null",
                "Orders.Price numeric 5,2 not null",
                "Orders.ProcessedAt timestamp with time zone not null",
                "Orders.Quantity integer 32,0 not null",
                "Orders.RejectionReason character varying 50 null",
                "Orders.Side character varying 10 not null",
                "Orders.Status character varying 10 not null",
                "Orders.SubmittedAt timestamp with time zone not null",
                "Orders.Symbol character varying 5 not null",
            ],
            columns.Order(StringComparer.Ordinal));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task GivenAcceptedAndRejectedOrders_WhenSaved_ThenTheyAreReadBackWithEveryValue()
    {
        var accepted = TestOrders.Create(Symbol.VALE3, OrderSide.Sell, 99_999, 999.99m);
        var rejected = TestOrders.Create(Symbol.VALE3, OrderSide.Sell, 1_000, 500.10m);
        await using (var context = CreateContext())
        {
            var exposure = await context.FinancialExposures.SingleAsync(e => e.Symbol == Symbol.VALE3);
            exposure.Process(accepted, ProcessedAt);
            exposure.Process(rejected, ProcessedAt.AddSeconds(1));
            context.Orders.AddRange(accepted, rejected);
            await context.SaveChangesAsync();
        }

        await using var reading = CreateContext();

        Assert.Equivalent(accepted, await reading.Orders.SingleAsync(o => o.Id == accepted.Id), strict: true);
        Assert.Equivalent(rejected, await reading.Orders.SingleAsync(o => o.Id == rejected.Id), strict: true);
        Assert.Equal(RejectionReason.ExposureLimitExceeded, rejected.RejectionReason);
        var saved = await reading.FinancialExposures.SingleAsync(e => e.Symbol == Symbol.VALE3);
        Assert.Equal(-99_998_000.01m, saved.CurrentExposure);
        Assert.Equal(ProcessedAt, saved.UpdatedAt);
        var stored = await reading.Database.SqlQuery<string>(
            $"""SELECT concat_ws(' ', "Symbol", "Side", "Status", "RejectionReason") AS "Value" FROM "Orders" """)
            .ToListAsync();
        Assert.Equal(
            ["VALE3 Sell Accepted", "VALE3 Sell Rejected ExposureLimitExceeded"], stored.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GivenOrderNotProcessed_WhenSaving_ThenItIsRefused()
    {
        await using var context = CreateContext();
        context.Orders.Add(TestOrders.Create());

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(
            PostgresErrorCodes.NotNullViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Theory]
    [InlineData("'PETR4', 'Hold', 1, 0.01, 'Accepted', NULL", "CK_Orders_Side")]
    [InlineData("'PETR4', 'Buy', 0, 0.01, 'Accepted', NULL", "CK_Orders_Quantity")]
    [InlineData("'PETR4', 'Buy', 100000, 0.01, 'Accepted', NULL", "CK_Orders_Quantity")]
    [InlineData("'PETR4', 'Buy', 1, 0, 'Accepted', NULL", "CK_Orders_Price")]
    [InlineData("'PETR4', 'Buy', 1, 0.01, 'Pending', NULL", "CK_Orders_Status")]
    [InlineData("'PETR4', 'Buy', 1, 0.01, 'Rejected', 'Other'", "CK_Orders_RejectionReason")]
    [InlineData("'PETR4', 'Buy', 1, 0.01, 'Rejected', NULL", "CK_Orders_RejectionReason_Status")]
    [InlineData("'PETR4', 'Buy', 1, 0.01, 'Accepted', 'ExposureLimitExceeded'", "CK_Orders_RejectionReason_Status")]
    [InlineData("'ITUB4', 'Buy', 1, 0.01, 'Accepted', NULL", "FK_Orders_FinancialExposures_Symbol")]
    public async Task GivenInvalidOrderRow_WhenInserted_ThenItsConstraintRefusesIt(string values, string constraint)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync($"""
            INSERT INTO "Orders"
                ("Symbol", "Side", "Quantity", "Price", "Status", "RejectionReason", "Id", "ClOrdId",
                "SubmittedAt", "ProcessedAt")
            VALUES ({values}, gen_random_uuid(), gen_random_uuid(), now(), now())
            """));

        Assert.Equal(constraint, exception.ConstraintName);
    }

    [Theory]
    [InlineData("100000000.00", true)]
    [InlineData("-100000000.00", true)]
    [InlineData("100000000.01", false)]
    [InlineData("-100000000.01", false)]
    public async Task GivenExposureAroundTheLimit_WhenUpdated_ThenOnlyTheAllowedRangeIsStored(string value, bool allowed)
    {
        var update = () => ExecuteAsync($"UPDATE \"FinancialExposures\" SET \"CurrentExposure\" = {value}");

        if (allowed)
        {
            await update();
            return;
        }

        var exception = await Assert.ThrowsAsync<PostgresException>(update);
        Assert.Equal("CK_FinancialExposures_CurrentExposure", exception.ConstraintName);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private OrderAccumulatorDbContext CreateContext() => PostgresFixture.CreateContext(_connectionString);
}
