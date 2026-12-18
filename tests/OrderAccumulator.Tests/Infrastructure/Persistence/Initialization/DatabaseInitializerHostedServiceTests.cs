using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OrderAccumulator.Application.Extensions;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Extensions;
using OrderAccumulator.Tests.Domain.Orders;
using OrderAccumulator.Tests.Infrastructure.Fix;
using static OrderAccumulator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderAccumulator.Tests.Infrastructure.Persistence.Initialization;

/// <summary>Starts the host composed as in Program.cs.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class DatabaseInitializerHostedServiceTests(PostgresFixture postgres) : IDisposable
{
    private readonly int _port = GetFreePort();
    private readonly TemporaryDirectory _stores = new();

    [Fact]
    public async Task GivenEmptyServer_WhenHostStarts_ThenEverySymbolHasZeroExposureAndFixPortIsOpen()
    {
        var connectionString = postgres.NewDatabase();
        using var host = BuildHost(connectionString);

        await host.StartAsync();

        await using var context = PostgresFixture.CreateContext(connectionString);
        var exposures = await context.FinancialExposures.OrderBy(e => e.Symbol).ToListAsync();
        Assert.Equal([Symbol.PETR4, Symbol.VALE3, Symbol.VIIA4], exposures.Select(e => e.Symbol));
        Assert.All(exposures, exposure => Assert.Equal(0m, exposure.CurrentExposure));
        Assert.True(await IsPortOpenAsync());
        await host.StopAsync();
    }

    [Fact]
    public async Task GivenExposureAndOrderSaved_WhenHostStartsAgain_ThenBothArePreserved()
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();
        var order = TestOrders.Create(quantity: 100, price: 35.50m);
        await using (var context = PostgresFixture.CreateContext(connectionString))
        {
            (await context.FinancialExposures.SingleAsync(e => e.Symbol == order.Symbol))
                .Process(order, DateTimeOffset.UtcNow);
            context.Orders.Add(order);
            await context.SaveChangesAsync();
        }

        using var host = BuildHost(connectionString);
        await host.StartAsync();

        await using var reading = PostgresFixture.CreateContext(connectionString);
        Assert.Equal(3_550m, (await reading.FinancialExposures.SingleAsync(e => e.Symbol == order.Symbol)).CurrentExposure);
        Assert.Equal(order.Id, (await reading.Orders.SingleAsync()).Id);
        await host.StopAsync();
    }

    [Fact]
    public async Task GivenUnreachableDatabase_WhenHostStarts_ThenItFailsWithoutOpeningTheFixPort()
    {
        using var host = BuildHost($"Host=127.0.0.1;Port={GetFreePort()};Database=none;Username=none;Password=none");

        await Assert.ThrowsAnyAsync<Exception>(() => host.StartAsync());

        Assert.False(await IsPortOpenAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task GivenNoConnectionString_WhenHostStarts_ThenValidationFailsWithKeyMessage(string? connectionString)
    {
        using var host = BuildHost(connectionString);

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Equal(["Database:ConnectionString is required."], exception.Failures);
        Assert.False(await IsPortOpenAsync());
    }

    public void Dispose() => _stores.Dispose();

    private IHost BuildHost(string? connectionString)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = connectionString,
            ["Fix:AcceptHost"] = "127.0.0.1",
            ["Fix:Port"] = _port.ToString(),
            ["Fix:SenderCompId"] = UniqueCompId("ACC"),
            ["Fix:TargetCompId"] = UniqueCompId("GEN"),
            ["Fix:FileStorePath"] = _stores.Path,
        });
        builder.Services
            .AddOrderProcessing()
            .AddPersistence(builder.Configuration)
            .AddFixAcceptor(builder.Configuration);
        return builder.Build();
    }

    private async Task<bool> IsPortOpenAsync()
    {
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync("127.0.0.1", _port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
