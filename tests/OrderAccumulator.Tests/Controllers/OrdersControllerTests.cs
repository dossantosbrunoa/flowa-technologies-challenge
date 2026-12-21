using System.Diagnostics;
using System.Net;
using System.Text.Json;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Controllers;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Tests.Controllers;

/// <summary>HTTP contract only: neither the database nor the FIX acceptor is started.</summary>
public sealed class OrdersControllerTests : IDisposable
{
    private const string Route = "/api/orders";

    private static readonly Guid AcceptedId = Guid.Parse("8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59");
    private static readonly Guid RejectedId = Guid.Parse("1d6f0a52-7c2e-4b8a-a1f3-5e9d8c7b6a40");

    private readonly OrderAccumulatorFactory _factory = new();

    [Fact]
    public async Task GivenAPageOfOrders_WhenGetting_ThenReturnsNamesExactNumbersAndUtcTimes()
    {
        _factory.History = (_, _) => Task.FromResult(new OrderHistoryResult(
            [
                new OrderHistoryItemResult(AcceptedId, Symbol.PETR4, OrderSide.Sell, 1_000, 35.50m, 35_500.00m,
                    -35_500.00m, OrderStatus.Accepted, null,
                    new DateTimeOffset(2026, 12, 20, 13, 0, 0, 123, TimeSpan.Zero),
                    new DateTimeOffset(2026, 12, 20, 13, 0, 0, 456, TimeSpan.Zero)),
                new OrderHistoryItemResult(RejectedId, Symbol.VALE3, OrderSide.Buy, 99_999, 999.99m, 99_998_000.01m,
                    0m, OrderStatus.Rejected, RejectionReason.ExposureLimitExceeded,
                    new DateTimeOffset(2026, 12, 20, 12, 59, 59, TimeSpan.Zero),
                    new DateTimeOffset(2026, 12, 20, 12, 59, 59, TimeSpan.Zero)),
            ],
            Page: 2, PageSize: 10, TotalCount: 12, TotalPages: 2));

        using var response = await _factory.CreateClient().GetAsync($"{Route}?page=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            """{"items":["""
            + """{"orderId":"8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59","symbol":"PETR4","side":"Sell","quantity":1000,"price":35.50,"totalValue":35500.00,"exposureImpact":-35500.00,"status":"Accepted","rejectionReason":null,"submittedAt":"2026-12-20T13:00:00.123+00:00","processedAt":"2026-12-20T13:00:00.456+00:00"},"""
            + """{"orderId":"1d6f0a52-7c2e-4b8a-a1f3-5e9d8c7b6a40","symbol":"VALE3","side":"Buy","quantity":99999,"price":999.99,"totalValue":99998000.01,"exposureImpact":0,"status":"Rejected","rejectionReason":"ExposureLimitExceeded","submittedAt":"2026-12-20T12:59:59+00:00","processedAt":"2026-12-20T12:59:59+00:00"}"""
            + """],"page":2,"pageSize":10,"totalCount":12,"totalPages":2}""",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GivenNoParameters_WhenGetting_ThenListsEverythingNewestFirstTenPerPage()
    {
        using var response = await _factory.CreateClient().GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([new OrderFilter()], _factory.Filters);
        Assert.Equal("""{"items":[],"page":1,"pageSize":10,"totalCount":0,"totalPages":0}""",
            await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("processedAt", "desc", OrderSortField.ProcessedAt, SortDirection.Descending)]
    [InlineData("quantity", "asc", OrderSortField.Quantity, SortDirection.Ascending)]
    [InlineData("price", "desc", OrderSortField.Price, SortDirection.Descending)]
    [InlineData("totalValue", "asc", OrderSortField.TotalValue, SortDirection.Ascending)]
    public async Task GivenEveryParameter_WhenGetting_ThenPassesThemToTheService(
        string sortBy, string sortDirection, OrderSortField expectedField, SortDirection expectedDirection)
    {
        using var response = await _factory.CreateClient().GetAsync(
            $"{Route}?symbol=VIIA4&side=Sell&status=Rejected&sortBy={sortBy}&sortDirection={sortDirection}&page=3&pageSize=50");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [new OrderFilter(Symbol.VIIA4, OrderSide.Sell, OrderStatus.Rejected, expectedField, expectedDirection, 3, 50)],
            _factory.Filters);
    }

    [Theory]
    [InlineData("symbol=petr4", "symbol", "Symbol has an invalid value.")]
    [InlineData("symbol=0", "symbol", "Symbol has an invalid value.")]
    [InlineData("symbol=ITUB4", "symbol", "Symbol has an invalid value.")]
    [InlineData("symbol=", "symbol", "Symbol has an invalid value.")]
    [InlineData("symbol=PETR4&symbol=VALE3", "symbol", "Symbol has an invalid value.")]
    [InlineData("symbol=PETR4,VALE3", "symbol", "Symbol has an invalid value.")]
    [InlineData("side=buy", "side", "Side has an invalid value.")]
    [InlineData("side=1", "side", "Side has an invalid value.")]
    [InlineData("status=accepted", "status", "Status has an invalid value.")]
    [InlineData("status=New", "status", "Status has an invalid value.")]
    [InlineData("sortBy=ProcessedAt", "sortBy", "SortBy has an invalid value.")]
    [InlineData("sortBy=symbol", "sortBy", "SortBy has an invalid value.")]
    [InlineData("sortBy=0", "sortBy", "SortBy has an invalid value.")]
    [InlineData("sortDirection=DESC", "sortDirection", "SortDirection has an invalid value.")]
    [InlineData("sortDirection=Descending", "sortDirection", "SortDirection has an invalid value.")]
    [InlineData("page=abc", "page", "Page has an invalid value.")]
    [InlineData("page=-1", "page", "Page has an invalid value.")]
    [InlineData("page=+1", "page", "Page has an invalid value.")]
    [InlineData("page=1.0", "page", "Page has an invalid value.")]
    [InlineData("page=%201", "page", "Page has an invalid value.")]
    [InlineData("page=99999999999", "page", "Page has an invalid value.")]
    [InlineData("page=0", "page", OrdersController.PageMessage)]
    [InlineData("pageSize=15", "pageSize", "PageSize must be 10, 20 or 50.")]
    [InlineData("pageSize=0", "pageSize", "PageSize must be 10, 20 or 50.")]
    [InlineData("pageSize=100", "pageSize", "PageSize must be 10, 20 or 50.")]
    public async Task GivenInvalidParameter_WhenGetting_ThenReturnsItsErrorWithoutListing(
        string parameters, string key, string message)
    {
        using var response = await _factory.CreateClient().GetAsync($"{Route}?{parameters}");

        var errors = await ReadErrorsAsync(response);
        var error = Assert.Single(errors.EnumerateObject());
        Assert.Equal(key, error.Name);
        Assert.Equal([message], error.Value.EnumerateArray().Select(item => item.GetString()));
        Assert.Empty(_factory.Filters);
    }

    [Fact]
    public async Task GivenSeveralInvalidParameters_WhenGetting_ThenReturnsEveryError()
    {
        using var response = await _factory.CreateClient().GetAsync($"{Route}?symbol=x&sortDirection=up&page=0&pageSize=7");

        var errors = await ReadErrorsAsync(response);
        Assert.Equal(["sortDirection", "symbol"], errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal));
        Assert.Empty(_factory.Filters);
    }

    [Fact]
    public async Task GivenValidNamesAndInvalidPage_WhenGetting_ThenReturnsThePageRules()
    {
        using var response = await _factory.CreateClient().GetAsync($"{Route}?symbol=PETR4&page=0&pageSize=7");

        var errors = await ReadErrorsAsync(response);
        Assert.Equal(["page", "pageSize"], errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal));
        Assert.Empty(_factory.Filters);
    }

    [Fact]
    public async Task GivenUnknownParameter_WhenGetting_ThenItIsIgnored()
    {
        using var response = await _factory.CreateClient().GetAsync($"{Route}?limit=500");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([new OrderFilter()], _factory.Filters);
    }

    [Fact]
    public async Task GivenFailingService_WhenGetting_ThenReturnsGenericProblemWithoutInternalDetails()
    {
        _factory.History = (_, _) => throw new InvalidOperationException("Host=secret-database");

        using var response = await _factory.CreateClient().GetAsync(Route);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-database", body);
        Assert.DoesNotContain("InvalidOperationException", body);
    }

    [Fact]
    public async Task GivenServiceInProgress_WhenTheClientGivesUp_ThenItIsCancelled()
    {
        var started = new TaskCompletionSource();
        var cancelled = new TaskCompletionSource();
        _factory.History = async (_, token) =>
        {
            token.Register(cancelled.SetResult);
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new UnreachableException();
        };
        using var abort = new CancellationTokenSource();

        var request = _factory.CreateClient().GetAsync(Route, abort.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await abort.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task GivenOrders_WhenPosting_ThenTheRouteIsReadOnly()
    {
        using var response = await _factory.CreateClient().PostAsync(Route, null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    public void Dispose() => _factory.Dispose();

    private static async Task<JsonElement> ReadErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());
        return problem.RootElement.GetProperty("errors").Clone();
    }
}
