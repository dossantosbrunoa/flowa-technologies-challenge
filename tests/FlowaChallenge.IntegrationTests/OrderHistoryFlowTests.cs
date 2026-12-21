using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Posts orders to the OrderGenerator API and lists them from the OrderAccumulator API, correlated by the
/// identifier the page received.
/// </summary>
[Trait("Category", "Database")]
public sealed class OrderHistoryFlowTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly RunningApplications _applications = new(postgres.NewDatabase());

    [Fact]
    public async Task GivenAcceptedAndRejectedOrders_WhenListing_ThenEachAppearsOnceWithItsIdAndDecision()
    {
        await _applications.StartAsync();
        var buys = new List<Guid>();
        for (var i = 0; i < 4; i++)
            buys.Add(await PostAsync("Accepted", "Buy", 50_000, 500m));
        var rejected = await PostAsync("Rejected", "Buy", 1, 0.01m);
        var sold = await PostAsync("Accepted", "Sell", 1, 0.01m);

        var page = await _applications.GetOrdersAsync();

        Assert.Equal((1, 10, 6, 1), Totals(page));
        var items = page.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(
            [sold, rejected, .. Enumerable.Reverse(buys)],
            items.Select(item => item.GetProperty("orderId").GetGuid()));
        AssertOrder(items[0], "Sell", 1, 0.01m, 0.01m, -0.01m, "Accepted", null);
        AssertOrder(items[1], "Buy", 1, 0.01m, 0.01m, 0m, "Rejected", "ExposureLimitExceeded");
        AssertOrder(items[2], "Buy", 50_000, 500m, 25_000_000m, 25_000_000m, "Accepted", null);
        Assert.Equal(
            (await _applications.ReadSavedAsync()).Exposure,
            items.Sum(item => item.GetProperty("exposureImpact").GetDecimal()));
    }

    [Fact]
    public async Task GivenOrders_WhenFilteringSortingAndPaging_ThenTheApiAppliesThem()
    {
        await _applications.StartAsync();
        var small = await PostAsync("Accepted", "Buy", 10, 1m);
        var large = await PostAsync("Accepted", "Buy", 1_000, 50m);
        var sold = await PostAsync("Accepted", "Sell", 100, 2m);

        var buys = await _applications.GetOrdersAsync("?side=Buy&sortBy=totalValue&sortDirection=asc");
        var secondPage = await _applications.GetOrdersAsync("?page=2&pageSize=10");

        Assert.Equal([small, large], Ids(buys));
        Assert.Equal((1, 10, 2, 1), Totals(buys));
        Assert.Empty(Ids(secondPage));
        Assert.Equal((2, 10, 3, 1), Totals(secondPage));
        Assert.DoesNotContain(sold, Ids(buys));
    }

    [Fact]
    public async Task GivenAnswerLostAfterTheCommit_WhenResubmittedAndRestarted_ThenTheOrderIsListedOnce()
    {
        await _applications.StartAsync();
        var key = Guid.NewGuid();
        var cut = false;
        _applications.AfterCommit = () =>
        {
            if (cut)
                return;
            cut = true;
            _applications.CutConnection();
        };
        using (var unknown = await _applications.PostOrderAsync(key: key))
            Assert.Equal(HttpStatusCode.GatewayTimeout, unknown.StatusCode);
        _applications.RestoreConnection();
        await _applications.WaitForSessionAsync(loggedOn: true);

        Assert.Equal(key, await PostAsync("Accepted", "Buy", 1000, 35.50m, key));
        await _applications.StopAccumulatorAsync();
        await _applications.StartAccumulatorAsync();

        var page = await _applications.GetOrdersAsync();
        Assert.Equal([key], Ids(page));
        Assert.Equal(35_500m, page.GetProperty("items")[0].GetProperty("exposureImpact").GetDecimal());
        Assert.Equal(35_500m, (await _applications.ReadSavedAsync()).Exposure);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _applications.DisposeAsync().AsTask();

    private async Task<Guid> PostAsync(string expectedStatus, string side, int quantity, decimal price, Guid? key = null)
    {
        using var response = await _applications.PostOrderAsync(side, quantity, price, key);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedStatus, body.GetProperty("status").GetString());
        return body.GetProperty("orderId").GetGuid();
    }

    private static void AssertOrder(
        JsonElement item, string side, int quantity, decimal price, decimal totalValue, decimal exposureImpact,
        string status, string? rejectionReason)
    {
        Assert.Equal("PETR4", item.GetProperty("symbol").GetString());
        Assert.Equal(side, item.GetProperty("side").GetString());
        Assert.Equal(quantity, item.GetProperty("quantity").GetInt32());
        Assert.Equal(price, item.GetProperty("price").GetDecimal());
        Assert.Equal(totalValue, item.GetProperty("totalValue").GetDecimal());
        Assert.Equal(exposureImpact, item.GetProperty("exposureImpact").GetDecimal());
        Assert.Equal(status, item.GetProperty("status").GetString());
        Assert.Equal(rejectionReason, item.GetProperty("rejectionReason").GetString());
        Assert.True(item.GetProperty("processedAt").GetDateTimeOffset() >= item.GetProperty("submittedAt").GetDateTimeOffset().AddSeconds(-5));
    }

    private static Guid[] Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("orderId").GetGuid()).ToArray();

    private static (int Page, int PageSize, int TotalCount, int TotalPages) Totals(JsonElement page) =>
        (page.GetProperty("page").GetInt32(), page.GetProperty("pageSize").GetInt32(),
            page.GetProperty("totalCount").GetInt32(), page.GetProperty("totalPages").GetInt32());
}
