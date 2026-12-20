using OrderGenerator.Application.Results;
using OrderGenerator.Tests.Application.Gateways;

using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Tests.Controllers;

namespace OrderGenerator.Tests;

public class OpenApiDocumentTests(OrderGeneratorFactory factory)
    : IClassFixture<OrderGeneratorFactory>
{
    private const string DocumentRoute = "/openapi/v1.json";

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenRequestSchemaDescribesRequiredFieldsAndLimits()
    {
        var schemas = (await GetDocumentAsync())["components"]!["schemas"]!;
        var request = schemas["CreateOrderRequest"]!;
        var quantity = request["properties"]!["quantity"]!;
        var price = request["properties"]!["price"]!;

        Assert.Equal(["symbol", "side", "quantity", "price"], Strings(request["required"]));
        Assert.Equal("#/components/schemas/Symbol", request["properties"]!["symbol"]!["$ref"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OrderSide", request["properties"]!["side"]!["$ref"]!.GetValue<string>());
        Assert.Equal("integer", quantity["type"]!.GetValue<string>());
        Assert.Equal(1m, Number(quantity["minimum"]));
        Assert.Equal(99999m, Number(quantity["maximum"]));
        Assert.Equal("number", price["type"]!.GetValue<string>());
        Assert.Equal(0.01m, Number(price["minimum"]));
        Assert.Equal(999.99m, Number(price["maximum"]));
        Assert.Equal(0.01m, Number(price["multipleOf"]));
        Assert.Null(quantity["pattern"]);
        Assert.Null(price["pattern"]);
    }

    [Theory]
    [InlineData("Symbol", typeof(Symbol))]
    [InlineData("OrderSide", typeof(OrderSide))]
    [InlineData("OrderStatus", typeof(OrderStatus))]
    public async Task GivenDevelopment_WhenGettingDocument_ThenEnumsAreDocumentedAsNames(string schemaName, Type enumType)
    {
        var schema = (await GetDocumentAsync())["components"]!["schemas"]![schemaName]!;

        Assert.Equal("string", schema["type"]!.GetValue<string>());
        Assert.Equal(Enum.GetNames(enumType), Strings(schema["enum"]));
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenResponseSchemaRequiresAllFieldsExceptRejectionReason()
    {
        var response = (await GetDocumentAsync())["components"]!["schemas"]!["CreateOrderResponse"]!;

        Assert.Equal(["orderId", "status", "message"], Strings(response["required"]));
        Assert.Equal("uuid", response["properties"]!["orderId"]!["format"]!.GetValue<string>());
        Assert.Equal("#/components/schemas/OrderStatus", response["properties"]!["status"]!["$ref"]!.GetValue<string>());
        Assert.Equal(
            Enum.GetNames<OrderRejectionReason>(), Strings(response["properties"]!["rejectionReason"]!["enum"]));
    }

    [Theory]
    [InlineData("200", "application/json", "CreateOrderResponse")]
    [InlineData("400", "application/problem+json", "ValidationProblemDetails")]
    [InlineData("409", "application/problem+json", "ProblemDetails")]
    [InlineData("415", "application/problem+json", "ProblemDetails")]
    [InlineData("422", "application/problem+json", "ProblemDetails")]
    [InlineData("500", "application/problem+json", "ProblemDetails")]
    [InlineData("503", "application/problem+json", "ProblemDetails")]
    [InlineData("504", "application/problem+json", "ProblemDetails")]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOrderResponseIsDocumented(
        string statusCode, string contentType, string schemaName)
    {
        var responses = (await GetDocumentAsync())["paths"]!["/api/orders"]!["post"]!["responses"]!;
        var response = responses[statusCode];

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response["description"]?.GetValue<string>()));
        var content = Assert.Single(response["content"]!.AsObject());
        Assert.Equal(contentType, content.Key);
        Assert.Equal($"#/components/schemas/{schemaName}", content.Value!["schema"]!["$ref"]!.GetValue<string>());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyExpectedStatusCodesAreDocumented()
    {
        var responses = (await GetDocumentAsync())["paths"]!["/api/orders"]!["post"]!["responses"]!.AsObject();

        Assert.Equal(["200", "400", "409", "415", "422", "500", "503", "504"], responses.Select(r => r.Key).Order());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenIdempotencyKeyIsARequiredUuidHeaderWithoutExample()
    {
        var parameters = (await GetDocumentAsync())["paths"]!["/api/orders"]!["post"]!["parameters"]!;
        var key = Assert.Single(parameters.AsArray())!;

        Assert.Equal("Idempotency-Key", key["name"]!.GetValue<string>());
        Assert.Equal("header", key["in"]!.GetValue<string>());
        Assert.True(key["required"]?.GetValue<bool>());
        // A fixed example would be repeated from Swagger UI and answered with the first decision.
        Assert.Null(key["example"]);
        Assert.Equal("uuid", key["schema"]!["format"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(key["description"]?.GetValue<string>()));
    }

    [Fact]
    public async Task GivenDocumentedRequestExample_WhenPosted_ThenOrderIsAccepted()
    {
        var example = (await GetDocumentAsync())["components"]!["schemas"]!["CreateOrderRequest"]!["examples"]![0]!;
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, example.ToJsonString());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(gateway.Received);
    }

    [Fact]
    public async Task GivenDocumentedLimits_WhenPostingValuesInsideAndOutside_ThenRuntimeMatchesDocument()
    {
        var properties = (await GetDocumentAsync())["components"]!["schemas"]!["CreateOrderRequest"]!["properties"]!;
        var minQuantity = Number(properties["quantity"]!["minimum"]);
        var maxQuantity = Number(properties["quantity"]!["maximum"]);
        var minPrice = Number(properties["price"]!["minimum"]);
        var maxPrice = Number(properties["price"]!["maximum"]);
        var priceStep = Number(properties["price"]!["multipleOf"]);
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, minQuantity, minPrice));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, maxQuantity, maxPrice));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, minQuantity - 1, minPrice));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, maxQuantity + 1, minPrice));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, minQuantity, minPrice - priceStep));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, minQuantity, maxPrice + priceStep));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(client, minQuantity, minPrice + priceStep / 10));
        Assert.Equal(2, gateway.Received.Count);
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingSwaggerUi_ThenReturnsHtmlPage()
    {
        using var client = CreateClient("Development");

        using var response = await client.GetAsync("/swagger/index.html");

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
        using var client = CreateClient(environment);

        using var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private HttpClient CreateClient(string environment) =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment(environment)).CreateClient();

    private async Task<JsonNode> GetDocumentAsync()
    {
        using var client = CreateClient("Development");
        using var response = await client.GetAsync(DocumentRoute);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, decimal quantity, decimal price)
    {
        var json = string.Create(CultureInfo.InvariantCulture,
            $$"""{"symbol":"PETR4","side":"Buy","quantity":{{quantity}},"price":{{price}}}""");
        using var response = await OrdersApi.PostJsonAsync(client, json);
        return response.StatusCode;
    }

    private static string[] Strings(JsonNode? array) =>
        array!.AsArray().Select(item => item!.GetValue<string>()).ToArray();

    private static decimal Number(JsonNode? node) =>
        decimal.Parse(node!.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
}
