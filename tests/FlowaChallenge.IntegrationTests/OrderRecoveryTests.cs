using System.Net;
using System.Text.RegularExpressions;
using OrderAccumulator.Domain.Orders;

namespace FlowaChallenge.IntegrationTests;

/// <summary>
/// Interrupts the session at chosen moments and checks what QuickFIX/n recovers from the session stores
/// and that the exposure stays right. Logging on again proves nothing by itself: the tests look for the
/// messages asked for and resent.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class OrderRecoveryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    // FIX tags.
    private const int ClOrdId = 11;
    private const int ExecId = 17;
    private const int MsgSeqNum = 34;
    private const int MsgType = 35;
    private const int OrderId = 37;
    private const int PossDupFlag = 43;
    private const int SenderCompId = 49;
    private const int OrigSendingTime = 122;
    private const int ResetSeqNumFlag = 141;

    private readonly RunningApplications _applications = new(postgres.NewDatabase());
    private string? _firstOrderId;

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task GivenProcessedOrder_WhenApplicationsRestart_ThenSessionContinuesAndOrdersAreAccepted(
        bool restartGenerator, bool restartAccumulator)
    {
        await _applications.StartAsync();
        await _applications.PostOrderAsync(HttpStatusCode.OK);
        var lastSeqNum = _applications.AccumulatorLogs.FixMessages
            .Where(IsFromGenerator).Max(message => int.Parse(message[MsgSeqNum]!));

        if (restartGenerator)
            await _applications.StopGeneratorAsync();
        if (restartAccumulator)
            await _applications.StopAccumulatorAsync();
        await _applications.WaitForSessionAsync(loggedOn: false);
        if (restartAccumulator)
            await _applications.StartAccumulatorAsync();
        if (restartGenerator)
            _applications.StartGenerator();
        await _applications.WaitForSessionAsync(loggedOn: true);
        await _applications.PostOrderAsync(HttpStatusCode.OK);

        var logons = _applications.AccumulatorLogs.FixMessages.Where(message => message[MsgType] == "A").ToArray();
        Assert.True(int.Parse(logons.Last(IsFromGenerator)[MsgSeqNum]!) > lastSeqNum);
        Assert.All(logons, logon => Assert.Null(logon[ResetSeqNumFlag]));
        await AssertSavedAsync(orders: 2, exposure: 71_000m);
    }

    [Fact]
    public async Task GivenCrashBeforeProcessing_WhenAccumulatorReturns_ThenTheOrderIsResentAndCountedOnce()
    {
        await StartWithAnOrderAsync();
        _applications.BeforeProcessing = Once(_applications.CrashAccumulator);

        var orderId = await _applications.PostOrderAsync(HttpStatusCode.GatewayTimeout);
        await AssertSavedAsync(orders: 1, exposure: 35_500m);
        await _applications.RestartCrashedAccumulatorAsync();
        await WaitForLateAnswerAsync(orderId!, "Accepted");

        AssertOrderWasResentOnRequest(orderId!);
        await AssertSavedAsync(orders: 2, exposure: 71_000m);
        await AssertNextOrderGetsItsOwnAnswerAsync(orderId!);
    }

    [Theory]
    [InlineData(1_000, 35.50, OrderStatus.Accepted, 71_000.00)]
    [InlineData(99_999, 999.99, OrderStatus.Rejected, 35_500.00)]
    public async Task GivenCrashAfterTheCommit_WhenAccumulatorReturns_ThenTheSavedDecisionIsAnsweredWithoutCountingAgain(
        int quantity, decimal price, OrderStatus decision, decimal expectedExposure)
    {
        // 35,500.00 + 99,999 x 999.99 = 100,033,500.01: only the larger order exceeds the limit.
        await StartWithAnOrderAsync();
        _applications.AfterCommit = Once(_applications.CrashAccumulator);

        var orderId = await _applications.PostOrderAsync(HttpStatusCode.GatewayTimeout, quantity, price);
        var (_, savedBefore) = await _applications.ReadSavedAsync();
        var saved = savedBefore.Single(order => order.ClOrdId == Guid.Parse(orderId!));
        Assert.Equal(decision, saved.Status);
        Assert.Empty(ReportsAbout(orderId!));
        await _applications.RestartCrashedAccumulatorAsync();
        await WaitForLateAnswerAsync(orderId!, decision.ToString());

        AssertOrderWasResentOnRequest(orderId!);
        Assert.Contains(_applications.AccumulatorLogs.MessagesAbout(orderId!),
            message => message.Contains($"already processed, decision {decision} repeated"));
        Assert.Equal(saved.Id.ToString(), Assert.Single(ReportsAbout(orderId!)).OrderId);
        await AssertSavedAsync(orders: 2, expectedExposure);
        await AssertNextOrderGetsItsOwnAnswerAsync(orderId!);
    }

    [Fact]
    public async Task GivenConnectionLostBeforeTheReport_WhenItReturns_ThenTheSameReportIsResentAndIgnored()
    {
        await StartWithAnOrderAsync();
        _applications.AfterCommit = Once(_applications.CutConnection);

        var orderId = await _applications.PostOrderAsync(HttpStatusCode.GatewayTimeout);
        await RunningApplications.WaitUntilAsync(() => ReportsAbout(orderId!).Length == 1, "No report was created.");
        _applications.RestoreConnection();
        await WaitForLateAnswerAsync(orderId!, "Accepted");

        // The report is repeated by the protocol, unlike a report about an order processed again.
        var report = Assert.Single(ReportsAbout(orderId!));
        var resent = Assert.Single(_applications.AccumulatorLogs.FixMessages,
            message => message[MsgType] == "8" && message[PossDupFlag] == "Y" && message[ClOrdId] == orderId);
        Assert.Equal(report.ExecId, resent[ExecId]);
        Assert.Equal(report.OrderId, resent[OrderId]);
        Assert.Contains(_applications.AccumulatorLogs.FixMessages,
            message => message[MsgType] == "2" && IsFromGenerator(message));
        await AssertSavedAsync(orders: 2, exposure: 71_000m);
        await AssertNextOrderGetsItsOwnAnswerAsync(orderId!);
    }

    [Fact]
    public async Task GivenConcurrentOrders_WhenAccumulatorCrashesAmongThem_ThenEachOneSentIsCountedOnce()
    {
        await StartWithAnOrderAsync();
        var processed = 0;
        _applications.AfterCommit = () =>
        {
            if (++processed == 5)
                _applications.CrashAccumulator();
        };

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _applications.PostOrderAsync()));
        await _applications.RestartCrashedAccumulatorAsync();

        var answered = await ReadOrderIdsAsync(responses, HttpStatusCode.OK);
        var unknown = await ReadOrderIdsAsync(responses, HttpStatusCode.GatewayTimeout);
        var notSent = responses.Count(response => response.StatusCode == HttpStatusCode.ServiceUnavailable);
        Assert.Equal(20, answered.Length + unknown.Length + notSent);
        Assert.NotEmpty(unknown);
        foreach (var orderId in unknown)
            await WaitForLateAnswerAsync(orderId, "Accepted");

        var (exposure, orders) = await _applications.ReadSavedAsync();
        Assert.Equal(
            answered.Concat(unknown).Order(),
            orders.Select(order => order.ClOrdId.ToString()).Where(id => id != _firstOrderId).Order());
        Assert.Equal(orders.Length * 35_500m, exposure);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _applications.DisposeAsync().AsTask();

    private async Task StartWithAnOrderAsync()
    {
        await _applications.StartAsync();
        _firstOrderId = await _applications.PostOrderAsync(HttpStatusCode.OK);
    }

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

    /// <summary>The order was already answered as unknown, so the OrderGenerator only logs the answer.</summary>
    private Task WaitForLateAnswerAsync(string orderId, string outcome) => RunningApplications.WaitUntilAsync(
        () => _applications.GeneratorLogs.MessagesAbout(orderId)
            .Any(message => message.Contains($"ExecutionReport {outcome} ignored")),
        $"No late answer {outcome} for the order {orderId}.");

    private void AssertOrderWasResentOnRequest(string orderId)
    {
        var messages = _applications.AccumulatorLogs.FixMessages;
        var requested = Array.FindIndex(messages, message => message[MsgType] == "2" && !IsFromGenerator(message));
        var resent = Array.FindIndex(messages, message =>
            message[MsgType] == "D" && message[ClOrdId] == orderId && message[PossDupFlag] == "Y");
        Assert.True(requested >= 0, "The OrderAccumulator sent no ResendRequest.");
        Assert.True(resent > requested, "The order was not resent after the ResendRequest.");
        Assert.NotNull(messages[resent][OrigSendingTime]);
    }

    private async Task AssertNextOrderGetsItsOwnAnswerAsync(string previousOrderId)
    {
        var orderId = await _applications.PostOrderAsync(HttpStatusCode.OK);

        Assert.NotEqual(previousOrderId, orderId);
        Assert.DoesNotContain(_applications.GeneratorLogs.Messages, message => message.Contains("8=FIX.4.4"));
    }

    private async Task AssertSavedAsync(int orders, decimal exposure)
    {
        var saved = await _applications.ReadSavedAsync();

        Assert.Equal(orders, saved.Orders.Length);
        Assert.Equal(exposure, saved.Exposure);
    }

    /// <summary>The identifiers of each ExecutionReport the OrderAccumulator created about the order.</summary>
    private (string OrderId, string ExecId)[] ReportsAbout(string orderId) =>
        _applications.AccumulatorLogs.MessagesAbout(orderId)
            .Select(message => ReportPattern().Match(message))
            .Where(match => match.Success)
            .Select(match => (match.Groups[1].Value, match.Groups[2].Value))
            .ToArray();

    [GeneratedRegex(@"sending ExecutionReport \w+ \(OrderID (\S+), ExecID (\S+)\)")]
    private static partial Regex ReportPattern();

    private bool IsFromGenerator(RawFixMessage message) => message[SenderCompId] == _applications.GeneratorCompId;

    private static async Task<string[]> ReadOrderIdsAsync(HttpResponseMessage[] responses, HttpStatusCode status) =>
        (await Task.WhenAll(responses
            .Where(response => response.StatusCode == status)
            .Select(RunningApplications.ReadOrderIdAsync))).Select(id => id!).ToArray();
}
