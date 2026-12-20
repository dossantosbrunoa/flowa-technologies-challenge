using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Submits the same order again with its Idempotency-Key, through both applications and a real
/// PostgreSQL, and checks that it is counted once.
/// </summary>
[Trait("Category", "Database")]
public sealed class OrderResubmissionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const decimal OrderValue = 35_500m;

    private readonly RunningApplications _applications = new(postgres.NewDatabase());
    private readonly Guid _key = Guid.NewGuid();

    [Fact]
    public async Task GivenAcceptedOrder_WhenResubmitting_ThenTheSameDecisionIsAnsweredAndCountedOnce()
    {
        await _applications.StartAsync();

        await AssertAnsweredAsync("Accepted");
        await AssertAnsweredAsync("Accepted");

        await AssertSavedAsync(orders: 1, OrderValue);
    }

    [Fact]
    public async Task GivenRejectedOrder_WhenResubmittingWithRoomInTheLimit_ThenItIsStillRejected()
    {
        await _applications.StartAsync();
        for (var i = 0; i < 4; i++)
            (await _applications.PostOrderAsync("Buy", 50_000, 500m)).EnsureSuccessStatusCode();
        await AssertAnsweredAsync("Rejected");
        (await _applications.PostOrderAsync("Sell", 50_000, 500m)).EnsureSuccessStatusCode();

        await AssertAnsweredAsync("Rejected");

        await AssertSavedAsync(orders: 6, exposure: 75_000_000m);
    }

    [Fact]
    public async Task GivenAnswerLostAfterTheCommit_WhenResubmitting_ThenTheDecisionIsRecovered()
    {
        await _applications.StartAsync();
        _applications.AfterCommit = Once(_applications.CutConnection);
        await AssertUnknownAsync();
        await AssertSavedAsync(orders: 1, OrderValue);

        _applications.RestoreConnection();
        await _applications.WaitForSessionAsync(loggedOn: true);
        await AssertAnsweredAsync("Accepted");

        await AssertSavedAsync(orders: 1, OrderValue);
    }

    [Fact]
    public async Task GivenFailureBeforeSaving_WhenResubmitting_ThenTheOrderIsProcessed()
    {
        await _applications.StartAsync();
        _applications.BeforeProcessing = Once(() => throw new InvalidOperationException("Simulated failure."));
        await AssertUnknownAsync();
        await AssertSavedAsync(orders: 0, exposure: 0m);

        await AssertAnsweredAsync("Accepted");

        await AssertSavedAsync(orders: 1, OrderValue);
    }

    [Fact]
    public async Task GivenOrderAlsoResentByTheProtocol_WhenResubmitting_ThenBothMessagesCountOnce()
    {
        await _applications.StartAsync();
        _applications.BeforeProcessing = Once(_applications.CrashAccumulator);
        await AssertUnknownAsync();

        await _applications.RestartCrashedAccumulatorAsync();
        await _applications.WaitForSessionAsync(loggedOn: true);
        await AssertAnsweredAsync("Accepted");

        // FIX tags: 35 MsgType, 11 ClOrdID, 43 PossDupFlag, 34 MsgSeqNum.
        var received = _applications.AccumulatorLogs.FixMessages
            .Where(message => message[35] == "D" && message[11] == _key.ToString()).ToArray();
        Assert.Contains(received, message => message[43] == "Y");
        Assert.Equal(2, received.Select(message => message[34]).Distinct().Count());
        await AssertSavedAsync(orders: 1, OrderValue);
    }

    [Theory]
    [InlineData("Buy", 2000, 35.50)]
    [InlineData("Sell", 1000, 35.50)]
    [InlineData("Buy", 1000, 35.51)]
    public async Task GivenSavedOrder_WhenItsKeyComesWithOtherTerms_ThenReturns422AndNothingChanges(
        string side, int quantity, decimal price)
    {
        await _applications.StartAsync();
        await AssertAnsweredAsync("Accepted");

        using var response = await _applications.PostOrderAsync(side, quantity, price, _key);

        // Also proves that the text of the refusal is the same in both applications.
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "IdempotencyKeyReused");
        await AssertSavedAsync(orders: 1, OrderValue);
        await AssertAnsweredAsync("Accepted");
    }

    [Fact]
    public async Task GivenOrderBeingProcessed_WhenSubmittingItAtTheSameTime_ThenOnlyOneIsSent()
    {
        await _applications.StartAsync();
        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        _applications.BeforeProcessing = () =>
        {
            entered.Release();
            release.Wait(TimeSpan.FromSeconds(20));
        };
        var first = _applications.PostOrderAsync(key: _key);
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(20)), "The first order did not arrive.");

        using var second = await _applications.PostOrderAsync(key: _key);
        release.Set();

        await AssertProblemAsync(second, HttpStatusCode.Conflict, "SubmissionInProgress");
        Assert.Equal(HttpStatusCode.OK, (await first).StatusCode);
        Assert.Single(_applications.AccumulatorLogs.FixMessages, message => message[35] == "D");
        await AssertSavedAsync(orders: 1, OrderValue);
    }

    [Fact]
    public async Task GivenSameData_WhenPostingWithAnotherKey_ThenItIsAnotherOrder()
    {
        await _applications.StartAsync();
        await AssertAnsweredAsync("Accepted");

        using var other = await _applications.PostOrderAsync(key: Guid.NewGuid());

        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        await AssertSavedAsync(orders: 2, 2 * OrderValue);
    }

    [Fact]
    public async Task GivenUnknownResult_WhenGeneratorRestarts_ThenResubmittingRecoversTheDecision()
    {
        await _applications.StartAsync();
        _applications.AfterCommit = Once(_applications.CutConnection);
        await AssertUnknownAsync();

        await _applications.StopGeneratorAsync();
        _applications.RestoreConnection();
        _applications.StartGenerator();
        await _applications.WaitForSessionAsync(loggedOn: true);
        await AssertAnsweredAsync("Accepted");

        await AssertSavedAsync(orders: 1, OrderValue);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _applications.DisposeAsync().AsTask();

    private static Action Once(Action action)
    {
        var done = false;
        return () =>
        {
            if (done)
                return;
            done = true;
            action();
        };
    }

    private async Task AssertAnsweredAsync(string expectedStatus)
    {
        using var response = await _applications.PostOrderAsync(key: _key);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedStatus, body.GetProperty("status").GetString());
        Assert.Equal(_key, body.GetProperty("orderId").GetGuid());
    }

    private async Task AssertUnknownAsync()
    {
        using var response = await _applications.PostOrderAsync(key: _key);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal(_key.ToString(), await RunningApplications.ReadOrderIdAsync(response));
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus, string expectedCode)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedCode, body.GetProperty("code").GetString());
    }

    private async Task AssertSavedAsync(int orders, decimal exposure)
    {
        var saved = await _applications.ReadSavedAsync();

        Assert.Equal(orders, saved.Orders.Length);
        Assert.Equal(exposure, saved.Exposure);
    }
}
