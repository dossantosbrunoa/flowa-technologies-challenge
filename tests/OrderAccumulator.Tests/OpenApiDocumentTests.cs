using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Tests.Controllers;

namespace OrderAccumulator.Tests;

public sealed class OpenApiDocumentTests : IDisposable
{
    private const string DocumentRoute = "/openapi/v1.json";
    private const string ExposuresRoute = "/api/exposures";

    private readonly OrderAccumulatorFactory _factory = new();

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyTheExposureRouteIsDocumented()
    {
        var paths = (await GetDocumentAsync())["paths"]!.AsObject();

        var path = Assert.Single(paths);
        Assert.Equal(ExposuresRoute, path.Key);
        Assert.Equal(["get"], path.Value!.AsObject().Select(operation => operation.Key));
    }

    [Theory]
    [InlineData("200", "application/json")]
    [InlineData("500", "application/problem+json")]
    public async Task GivenDevelopment_WhenGettingDocument_ThenEachResponseHasDescriptionAndContentType(
        string statusCode, string contentType)
    {
        var response = (await GetOperationAsync())["responses"]![statusCode]!;

        Assert.False(string.IsNullOrWhiteSpace(response["description"]?.GetValue<string>()));
        var content = Assert.Single(response["content"]!.AsObject());
        Assert.Equal(contentType, content.Key);
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenOnlyExpectedStatusCodesAreDocumented()
    {
        var responses = (await GetOperationAsync())["responses"]!.AsObject();

        Assert.Equal(["200", "500"], responses.Select(response => response.Key).Order());
    }

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenSuccessIsAListOfExposuresAndFailureIsAProblem()
    {
        var responses = (await GetOperationAsync())["responses"]!;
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

    [Fact]
    public async Task GivenDevelopment_WhenGettingDocument_ThenSymbolIsDocumentedAsNames()
    {
        var symbol = (await GetDocumentAsync())["components"]!["schemas"]!["Symbol"]!;

        Assert.Equal("string", symbol["type"]!.GetValue<string>());
        Assert.Equal(Enum.GetNames<Symbol>(), Strings(symbol["enum"]));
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

    private async Task<JsonNode> GetOperationAsync() =>
        (await GetDocumentAsync())["paths"]![ExposuresRoute]!["get"]!;

    private static string[] Strings(JsonNode? array) =>
        array!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
}
