using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OrderAccumulator.Infrastructure.Options;
using OrderAccumulator.Tests.Infrastructure.Fix;
using OrderAccumulator.Tests.Infrastructure.Persistence;
using static OrderAccumulator.Tests.Infrastructure.Fix.FixTestSupport;

namespace OrderAccumulator.Tests;

/// <summary>Runs Program.cs with its real configuration files, HTTP server, FIX acceptor and PostgreSQL.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Database")]
public sealed class ApplicationStartTests(PostgresFixture postgres) : IDisposable
{
    private readonly int _httpPort = GetFreePort();
    private readonly TemporaryDirectory _stores = new();
    private readonly FixSessionOptions _options = new()
    {
        Port = GetFreePort(),
        SenderCompId = UniqueCompId("ACC"),
        TargetCompId = UniqueCompId("GEN"),
    };

    [Fact]
    public async Task GivenDatabase_WhenRunning_ThenServesHttpAndFixAndLogsOutOnStop()
    {
        using var initiator = new TestFixInitiator(
            _options.Port, _options.TargetCompId, _options.SenderCompId, _stores.Combine("generator"));
        await using (var factory = CreateFactory(postgres.NewDatabase()))
        {
            factory.StartServer();
            initiator.Start();

            using var client = new HttpClient();
            var exposures = await client.GetFromJsonAsync<JsonElement>($"http://127.0.0.1:{_httpPort}/api/exposures");
            Assert.Equal(
                ["PETR4", "VALE3", "VIIA4"],
                exposures.EnumerateArray().Select(exposure => exposure.GetProperty("symbol").GetString()));
            Assert.True(await WaitUntilAsync(() => initiator.IsLoggedOn));
        }

        Assert.True(await WaitUntilAsync(() => initiator.LogoutsReceived >= 1));
        Assert.False(await IsOpenAsync(_httpPort));
        initiator.Stop();
    }

    [Fact]
    public async Task GivenUnreachableDatabase_WhenStarting_ThenNeitherHttpNorFixIsOpened()
    {
        await using var factory = CreateFactory(
            $"Host=127.0.0.1;Port={GetFreePort()};Database=none;Username=none;Password=none");

        Assert.ThrowsAny<Exception>(factory.StartServer);

        Assert.False(await IsOpenAsync(_httpPort));
        Assert.False(await IsOpenAsync(_options.Port));
    }

    public void Dispose() => _stores.Dispose();

    private WebApplicationFactory<Program> CreateFactory(string connectionString)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseUrls($"http://127.0.0.1:{_httpPort}")
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = connectionString,
                ["Fix:Port"] = _options.Port.ToString(),
                ["Fix:SenderCompId"] = _options.SenderCompId,
                ["Fix:TargetCompId"] = _options.TargetCompId,
                ["Fix:FileStorePath"] = _stores.Combine("accumulator"),
            })));
        factory.UseKestrel();
        return factory;
    }

    private static async Task<bool> IsOpenAsync(int port)
    {
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync("127.0.0.1", port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
