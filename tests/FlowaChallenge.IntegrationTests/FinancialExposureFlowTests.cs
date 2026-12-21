using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Posts orders to the OrderGenerator API and gets the exposures from the OrderAccumulator API, always
/// comparing them with the saved value.
/// </summary>
[Trait("Category", "Database")]
public sealed class FinancialExposureFlowTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly RunningApplications _applications = new(postgres.NewDatabase());

    [Fact]
    public async Task GivenOrdersOnBothSides_WhenGettingExposures_ThenTheExposureKeepsItsSign()
    {
        await _applications.StartAsync();
        await AssertExposureAsync(0m, 0m);

        await PostAsync("Accepted", "Buy", 1_000, 35.50m);
        await AssertExposureAsync(35_500m, 0.0355m);

        await PostAsync("Accepted", "Sell", 3_000, 35.50m);
        await AssertExposureAsync(-71_000m, 0.071m);
    }

    [Theory]
    [InlineData("Buy", 100_000_000)]
    [InlineData("Sell", -100_000_000)]
    public async Task GivenExactLimit_WhenAnOrderIsRejected_ThenTheExposureIsPreserved(string side, decimal expected)
    {
        await _applications.StartAsync();
        for (var i = 0; i < 4; i++)
            await PostAsync("Accepted", side, 50_000, 500m);
        await AssertExposureAsync(expected, 100m);

        await PostAsync("Rejected", side, 1, 0.01m);

        await AssertExposureAsync(expected, 100m);
    }

    [Fact]
    public async Task GivenAcceptedOrder_WhenResubmittedAndRestarted_ThenTheExposureCountsItOnce()
    {
        await _applications.StartAsync();
        var key = Guid.NewGuid();

        await PostAsync("Accepted", "Buy", 1_000, 35.50m, key);
        await PostAsync("Accepted", "Buy", 1_000, 35.50m, key);
        await AssertExposureAsync(35_500m, 0.0355m);

        await _applications.StopAccumulatorAsync();
        await _applications.StartAccumulatorAsync();
        await AssertExposureAsync(35_500m, 0.0355m);
    }

    [Fact]
    public async Task GivenOrderBeingProcessed_WhenGettingExposures_ThenAnswersTheSavedValueWithoutWaiting()
    {
        await _applications.StartAsync();
        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        _applications.BeforeProcessing = () =>
        {
            entered.Release();
            release.Wait(TimeSpan.FromSeconds(20));
        };
        var order = _applications.PostOrderAsync();
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(20)), "The order did not arrive.");

        try
        {
            await AssertExposureAsync(0m, 0m);
            Assert.False(order.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(HttpStatusCode.OK, (await order).StatusCode);
        await AssertExposureAsync(35_500m, 0.0355m);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _applications.DisposeAsync().AsTask();

    private async Task PostAsync(string expectedStatus, string side, int quantity, decimal price, Guid? key = null)
    {
        using var response = await _applications.PostOrderAsync(side, quantity, price, key);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedStatus, body.GetProperty("status").GetString());
    }

    /// <summary>Checks PETR4, which receives every order, and that the other symbols stay at zero.</summary>
    private async Task AssertExposureAsync(decimal expected, decimal expectedUtilization)
    {
        var exposures = await _applications.GetExposuresAsync();

        Assert.Equal(["PETR4", "VALE3", "VIIA4"], exposures.Select(e => e.GetProperty("symbol").GetString()));
        Assert.Equal([expected, 0m, 0m], exposures.Select(e => e.GetProperty("currentExposure").GetDecimal()));
        Assert.Equal(
            [expectedUtilization, 0m, 0m], exposures.Select(e => e.GetProperty("utilizationPercentage").GetDecimal()));
        Assert.All(exposures, e => Assert.Equal(100_000_000m, e.GetProperty("limit").GetDecimal()));
        Assert.Equal(expected, (await _applications.ReadSavedAsync()).Exposure);
    }
}
