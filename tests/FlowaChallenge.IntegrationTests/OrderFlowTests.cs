using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Runs both applications in this process, connected by a real FIX session: each test posts orders
/// to the OrderGenerator API and checks the answer given by the OrderAccumulator, which saves them in
/// a real PostgreSQL.
/// </summary>
[Trait("Category", "Database")]
public sealed class OrderFlowTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly RunningApplications _applications = new(postgres.NewDatabase());

    [Fact]
    public async Task GivenOrdersUpToTheExactLimit_WhenPostingMore_ThenOnlyTheOneExceedingItIsRejected()
    {
        await _applications.StartAsync();

        // 4 x 50,000 x 500.00 = 100,000,000.00
        for (var i = 0; i < 4; i++)
            await AssertAnswerAsync("Buy", 50_000, 500m, "Accepted", "Order accepted successfully.");
        var rejectedId = await AssertAnswerAsync(
            "Buy", 1, 0.01m, "Rejected", "Financial exposure limit exceeded.");
        await AssertAnswerAsync("Sell", 1, 0.01m, "Accepted", "Order accepted successfully.");

        var (exposure, orders) = await _applications.ReadSavedAsync();
        var rejectedOrderId = orders.Single(order => order.ClOrdId == Guid.Parse(rejectedId)).Id;
        Assert.Contains(_applications.GeneratorLogs.MessagesAbout(rejectedId), message =>
            message.Contains("ExecutionReport Rejected received")
            && message.Contains("text Financial exposure limit exceeded.")
            && message.Contains($"(OrderID {rejectedOrderId},"));
        Assert.Equal(99_999_999.99m, exposure);
        Assert.Equal(6, orders.Length);
    }

    [Fact]
    public async Task GivenAcceptedOrder_WhenReadingLogs_ThenEveryStepCarriesItsIdWithoutRawMessages()
    {
        await _applications.StartAsync();

        using var response = await _applications.PostOrderAsync();

        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetString();
        Assert.Collection(
            _applications.GeneratorLogs.MessagesAbout(orderId!),
            message => Assert.Contains("received (Buy 1000 PETR4 at 35.50)", message),
            message => Assert.Contains("sending NewOrderSingle", message),
            message => Assert.Contains("ExecutionReport Accepted received", message),
            message => Assert.Contains("submission finished as Accepted", message));
        Assert.Collection(
            _applications.AccumulatorLogs.MessagesAbout(orderId!),
            message => Assert.Contains("NewOrderSingle received (Buy 1000 PETR4 at 35.50)", message),
            message => Assert.Contains("decision Accepted (reason none, PETR4 exposure 35500.00)", message),
            message => Assert.Contains("sending ExecutionReport New", message));
        Assert.DoesNotContain(_applications.GeneratorLogs.Messages, message => message.Contains("8=FIX.4.4"));
    }

    [Fact]
    public async Task GivenConcurrentOrders_WhenPosting_ThenEachGetsItsOwnAnswer()
    {
        await _applications.StartAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _applications.PostOrderAsync()));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async response =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetString()!));
        Assert.Equal(20, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(3, _applications.AccumulatorLogs.MessagesAbout(id).Length));
        var (exposure, orders) = await _applications.ReadSavedAsync();
        Assert.Equal(20 * 35_500m, exposure);
        Assert.Equal(20, orders.Length);
    }

    [Fact]
    public async Task GivenAccumulatorStopsAndRestarts_WhenPosting_ThenReturns503AndThenKeepsAccumulating()
    {
        await _applications.StartAsync();
        using var first = await _applications.PostOrderAsync();
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        await _applications.StopAccumulatorAsync();
        await _applications.WaitForSessionAsync(loggedOn: false);
        using var unavailable = await _applications.PostOrderAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);

        await _applications.StartAccumulatorAsync();
        await _applications.WaitForSessionAsync(loggedOn: true);
        using var answered = await _applications.PostOrderAsync();
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        var (exposure, orders) = await _applications.ReadSavedAsync();
        Assert.Equal(71_000m, exposure);
        Assert.Equal(2, orders.Length);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _applications.DisposeAsync().AsTask();

    private async Task<string> AssertAnswerAsync(
        string side, int quantity, decimal price, string expectedStatus, string expectedMessage)
    {
        using var response = await _applications.PostOrderAsync(side, quantity, price);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedStatus, body.GetProperty("status").GetString());
        Assert.Equal(expectedMessage, body.GetProperty("message").GetString());
        return body.GetProperty("orderId").GetString()!;
    }
}
