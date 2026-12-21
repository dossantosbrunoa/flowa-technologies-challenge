using System.Net;
using System.Text.Json;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Controllers;

/// <summary>HTTP contract only: neither the database nor the FIX acceptor is started.</summary>
public sealed class FinancialExposuresControllerTests : IDisposable
{
    private readonly OrderAccumulatorFactory _factory = new();

    [Fact]
    public async Task GivenSavedExposures_WhenGetting_ThenReturnsNamesAndExactNumbers()
    {
        _factory.List = _ => Task.FromResult<IReadOnlyList<FinancialExposureResult>>(
        [
            new(Symbol.PETR4, -35_500.00m, 100_000_000m, 0.0355m),
            new(Symbol.VALE3, 99_999_999.99m, 100_000_000m, 99.99999999m),
            new(Symbol.VIIA4, 0m, 100_000_000m, 0m),
        ]);

        using var response = await _factory.CreateClient().GetAsync("/api/exposures");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            """[{"symbol":"PETR4","currentExposure":-35500.00,"limit":100000000,"utilizationPercentage":0.0355},"""
            + """{"symbol":"VALE3","currentExposure":99999999.99,"limit":100000000,"utilizationPercentage":99.99999999},"""
            + """{"symbol":"VIIA4","currentExposure":0,"limit":100000000,"utilizationPercentage":0}]""",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GivenFailingService_WhenGetting_ThenReturnsGenericProblemWithoutInternalDetails()
    {
        _factory.List = _ => throw new InvalidOperationException("Host=secret-database");

        using var response = await _factory.CreateClient().GetAsync("/api/exposures");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(500, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            "An error occurred while processing your request.", problem.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("secret-database", body);
        Assert.DoesNotContain("InvalidOperationException", body);
    }

    [Fact]
    public async Task GivenServiceInProgress_WhenTheClientGivesUp_ThenItIsCancelled()
    {
        var started = new TaskCompletionSource();
        var cancelled = new TaskCompletionSource();
        _factory.List = async token =>
        {
            token.Register(cancelled.SetResult);
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return [];
        };
        using var abort = new CancellationTokenSource();

        var request = _factory.CreateClient().GetAsync("/api/exposures", abort.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await abort.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task GivenExposures_WhenPosting_ThenTheRouteIsReadOnly()
    {
        using var response = await _factory.CreateClient().PostAsync("/api/exposures", null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    public void Dispose() => _factory.Dispose();
}
