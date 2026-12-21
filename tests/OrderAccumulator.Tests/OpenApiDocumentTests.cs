using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Tests.Controllers;

namespace OrderAccumulator.Tests;

public sealed class OpenApiDocumentTests : IDisposable
{
    private const string DocumentRoute = "/openapi/v1.json";
    private const string ExposuresRoute = "/api/exposures";
    private const string OrdersRoute = "/api/orders";

    private readonly OrderAccumulatorFactory _factory = new();

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyTheExposureAndOrderRoutesAreDocumented()
    {
        var paths = (await GetDocumentAsync())["paths"]!.AsObject();

        Assert.Equal([ExposuresRoute, OrdersRoute], paths.Select(path => path.Key).Order(StringComparer.Ordinal));
        Assert.All(paths, path => Assert.Equal(["get"], path.Value!.AsObject().Select(operation => operation.Key)));
    }

    [Theory]
    [InlineData("200", "application/json")]
    [InlineData("500", "application/problem+json")]
    public async Task GivenDevelopment_WhenGettingDocument_ThenEachExposureResponseHasDescriptionAndContentType(
        string statusCode, string contentType)
    {
        var response = (await GetOperationAsync(ExposuresRoute))["responses"]![statusCode]!;

        Assert.False(string.IsNullOrWhiteSpace(response["description"]?.GetValue<string>()));
        var content = Assert.Single(response["content"]!.AsObject());
        Assert.Equal(contentType, content.Key);
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyExpectedExposureStatusCodesAreDocumented()
    {
        var responses = (await GetOperationAsync(ExposuresRoute))["responses"]!.AsObject();

        Assert.Equal(["200", "500"], responses.Select(response => response.Key).Order());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenSuccessIsAListOfExposuresAndFailureIsAProblem()
    {
        var responses = (await GetOperationAsync(ExposuresRoute))["responses"]!;
        var success = responses["200"]!["content"]!["application/json"]!["schema"]!;
        var failure = responses["500"]!["content"]!["application/problem+json"]!["schema"]!;

        Assert.Equal("array", success["type"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/FinancialExposureResponse", success["items"]!["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/ProblemDetails", failure["$ref"]!.GetValue<string>());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenExposureRequiresAllFieldsWithExactNumbers()
    {
        var exposure = (await GetDocumentAsync())["components"]!["schemas"]!["FinancialExposureResponse"]!;
        var properties = exposure["properties"]!;

        Assert.Equal(["symbol", "currentExposure", "limit", "utilizationPercentage"], Strings(exposure["required"]));
        Assert.Equal("#/components/schemas/Symbol", properties["symbol"]!["$ref"]!.GetValue<string>());
        foreach (var name in new[] { "currentExposure", "limit", "utilizationPercentage" })
        {
            var number = properties[name]!;
            Assert.Equal("number", number["type"]!.GetValue<string>());
            // The values are exact decimals: neither floating point nor text.
            Assert.Null(number["format"]);
            Assert.Null(number["pattern"]);
        }
    }

    [Theory]
    [InlineData("Symbol", typeof(Symbol))]
    [InlineData("OrderSide", typeof(OrderSide))]
    [InlineData("OrderStatus", typeof(OrderStatus))]
    [InlineData("RejectionReason", typeof(RejectionReason))]
    public async Task GivenDevelopment_WhenGettingDocument_ThenEnumsAreDocumentedAsTheirNamesOnly(
        string schemaName, Type enumType)
    {
        var schema = (await GetDocumentAsync())["components"]!["schemas"]![schemaName]!;

        Assert.Equal("string", schema["type"]!.GetValue<string>());
        Assert.Equal(Enum.GetNames(enumType), Strings(schema["enum"]));
    }

    [Fact]
    public async Task GivenDocumentedSchema_WhenGettingExposures_ThenTheResponseHasExactlyTheDocumentedFields()
    {
        _factory.List = _ => Task.FromResult<IReadOnlyList<FinancialExposureResult>>(
            [new(Symbol.PETR4, -35_500.00m, 100_000_000m, 0.0355m)]);
        var documented = (await GetDocumentAsync())["components"]!["schemas"]!["FinancialExposureResponse"]!
            ["properties"]!.AsObject().Select(property => property.Key);

        var item = JsonNode.Parse(await CreateClient("Development").GetStringAsync(ExposuresRoute))!.AsArray().Single()!;

        Assert.Equal(documented.Order(), item.AsObject().Select(property => property.Key).Order());
        Assert.Equal("PETR4", item["symbol"]!.GetValue<string>());
        Assert.Equal(-35_500.00m, item["currentExposure"]!.GetValue<decimal>());
    }

    [Theory]
    [InlineData("200", "application/json", "OrderPageResponse")]
    [InlineData("400", "application/problem+json", "ValidationProblemDetails")]
    [InlineData("500", "application/problem+json", "ProblemDetails")]
    public async Task GivenDevelopment_WhenGettingDocument_ThenEachOrderResponseIsDocumented(
        string statusCode, string contentType, string schemaName)
    {
        var response = (await GetOperationAsync(OrdersRoute))["responses"]![statusCode]!;

        Assert.False(string.IsNullOrWhiteSpace(response["description"]?.GetValue<string>()));
        var content = Assert.Single(response["content"]!.AsObject());
        Assert.Equal(contentType, content.Key);
        Assert.Equal($"#/components/schemas/{schemaName}", content.Value!["schema"]!["$ref"]!.GetValue<string>());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyExpectedOrderStatusCodesAreDocumented()
    {
        var responses = (await GetOperationAsync(OrdersRoute))["responses"]!.AsObject();

        Assert.Equal(["200", "400", "500"], responses.Select(response => response.Key).Order());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOrderParametersAreOptionalQueryValuesWithDefaults()
    {
        var parameters = (await GetOperationAsync(OrdersRoute))["parameters"]!.AsArray().Select(node => node!).ToArray();

        Assert.Equal(
            ["symbol", "side", "status", "sortBy", "sortDirection", "page", "pageSize"],
            parameters.Select(parameter => parameter["name"]!.GetValue<string>()));
        Assert.All(parameters, parameter =>
        {
            Assert.Equal("query", parameter["in"]!.GetValue<string>());
            Assert.NotEqual(true, parameter["required"]?.GetValue<bool>());
            Assert.False(string.IsNullOrWhiteSpace(parameter["description"]?.GetValue<string>()));
        });
        var schemas = parameters.ToDictionary(parameter => parameter["name"]!.GetValue<string>(), parameter => parameter["schema"]!);
        Assert.Equal("#/components/schemas/Symbol", schemas["symbol"]["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OrderSide", schemas["side"]["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OrderStatus", schemas["status"]["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OrderSortBy", schemas["sortBy"]["$ref"]!.GetValue<string>());
        Assert.Equal("processedAt", schemas["sortBy"]["default"]!.GetValue<string>());
        Assert.Equal("desc", schemas["sortDirection"]["default"]!.GetValue<string>());
        Assert.Equal(("integer", 1), (schemas["page"]["type"]!.GetValue<string>(), schemas["page"]["default"]!.GetValue<int>()));
        Assert.Equal(("integer", 10), (schemas["pageSize"]["type"]!.GetValue<string>(), schemas["pageSize"]["default"]!.GetValue<int>()));
        // The description is an attribute constant: it must keep listing the accepted sizes.
        var pageSizeDescription = parameters.Single(parameter => parameter["name"]!.GetValue<string>() == "pageSize")
            ["description"]!.GetValue<string>();
        Assert.All(OrderFilter.PageSizes, size => Assert.Contains(size.ToString(CultureInfo.InvariantCulture), pageSizeDescription));
    }

    [Theory]
    [InlineData("OrderSortBy", new[] { "processedAt", "quantity", "price", "totalValue" })]
    [InlineData("OrderSortDirection", new[] { "desc", "asc" })]
    public async Task GivenDevelopment_WhenGettingDocument_ThenSortValuesAreTheirParameterNames(
        string schemaName, string[] expected)
    {
        var schema = (await GetDocumentAsync())["components"]!["schemas"]![schemaName]!;

        Assert.Equal("string", schema["type"]!.GetValue<string>());
        Assert.Equal(expected, Strings(schema["enum"]));
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOrderRequiresAllFieldsWithExactNumbersAndNullableReason()
    {
        var schemas = (await GetDocumentAsync())["components"]!["schemas"]!;
        var page = schemas["OrderPageResponse"]!;
        var order = schemas["OrderResponse"]!;
        var properties = order["properties"]!;

        Assert.Equal(["items", "page", "pageSize", "totalCount", "totalPages"], Strings(page["required"]));
        Assert.Equal("#/components/schemas/OrderResponse", page["properties"]!["items"]!["items"]!["$ref"]!.GetValue<string>());
        Assert.Equal(
            ["orderId", "symbol", "side", "quantity", "price", "totalValue", "exposureImpact", "status",
                "rejectionReason", "submittedAt", "processedAt"],
            Strings(order["required"]));
        Assert.Equal("uuid", properties["orderId"]!["format"]!.GetValue<string>());
        foreach (var name in new[] { "price", "totalValue", "exposureImpact" })
        {
            Assert.Equal("number", properties[name]!["type"]!.GetValue<string>());
            Assert.Null(properties[name]!["format"]);
        }
        Assert.Equal("date-time", properties["processedAt"]!["format"]!.GetValue<string>());
        Assert.Equal(
            ["{\"type\":\"null\"}", "{\"$ref\":\"#/components/schemas/RejectionReason\"}"],
            properties["rejectionReason"]!["oneOf"]!.AsArray().Select(option => option!.ToJsonString()));
    }

    [Fact]
    public async Task GivenDocumentedSchema_WhenGettingOrders_ThenThePageAndItsItemsHaveExactlyTheDocumentedFields()
    {
        _factory.History = (filter, _) => Task.FromResult(new OrderHistoryResult(
            [
                new OrderHistoryItemResult(Guid.NewGuid(), Symbol.PETR4, OrderSide.Buy, 100, 35.50m, 3_550m, 0m,
                    OrderStatus.Rejected, RejectionReason.ExposureLimitExceeded, DateTimeOffset.UnixEpoch,
                    DateTimeOffset.UnixEpoch),
            ],
            filter.Page, filter.PageSize, 1, 1));
        var schemas = (await GetDocumentAsync())["components"]!["schemas"]!;

        var page = JsonNode.Parse(await CreateClient("Development").GetStringAsync(OrdersRoute))!.AsObject();

        Assert.Equal(PropertyNames(schemas["OrderPageResponse"]!), page.Select(property => property.Key).Order());
        Assert.Equal(
            PropertyNames(schemas["OrderResponse"]!),
            page["items"]!.AsArray().Single()!.AsObject().Select(property => property.Key).Order());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingSwaggerUi_ThenReturnsHtmlPage()
    {
        using var response = await CreateClient("Development").GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("Production", DocumentRoute)]
    [InlineData("Production", "/swagger")]
    [InlineData("Production", "/swagger/index.html")]
    [InlineData("Staging", DocumentRoute)]
    [InlineData("Staging", "/swagger/index.html")]
    public async Task GivenEnvironmentOtherThanDevelopment_WhenGettingDocumentation_ThenReturns404(
        string environment, string route)
    {
        using var response = await CreateClient(environment).GetAsync(route);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose() => _factory.Dispose();

    // Outside Development there is no default connection string; the database is never reached here.
    private HttpClient CreateClient(string environment) =>
        _factory.WithWebHostBuilder(builder => builder
                .UseEnvironment(environment)
                .UseSetting("Database:ConnectionString", "Host=unused.invalid"))
            .CreateClient();

    private async Task<JsonNode> GetDocumentAsync()
    {
        using var response = await CreateClient("Development").GetAsync(DocumentRoute);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private async Task<JsonNode> GetOperationAsync(string route) =>
        (await GetDocumentAsync())["paths"]![route]!["get"]!;

    private static IEnumerable<string> PropertyNames(JsonNode schema) =>
        schema["properties"]!.AsObject().Select(property => property.Key).Order();

    private static string[] Strings(JsonNode? array) =>
        array!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
}
