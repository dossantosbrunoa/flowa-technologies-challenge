using System.Globalization;
using System.Net;
using System.Text.Json;
using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Tests.Application.Gateways;

namespace OrderGenerator.Tests.Controllers;

public class OrdersControllerTests(OrderGeneratorFactory factory)
    : IClassFixture<OrderGeneratorFactory>
{
    private const string QuantityRange = "Quantity must be an integer between 1 and 99999.";
    private const string PriceRange = "Price must be between 0.01 and 999.99.";
    private const string PricePrecision = "Price must be a multiple of 0.01.";
    private const string KeyInvalid = "Idempotency-Key must be a single non-zero UUID with hyphens and without quotes.";
    private const string BodyRequired = "The request body is required.";
    private const string BodyInvalid = "The request body is invalid.";

    [Theory]
    [InlineData("PETR4", "Buy", Symbol.PETR4, OrderSide.Buy)]
    [InlineData("PETR4", "Sell", Symbol.PETR4, OrderSide.Sell)]
    [InlineData("VALE3", "Buy", Symbol.VALE3, OrderSide.Buy)]
    [InlineData("VALE3", "Sell", Symbol.VALE3, OrderSide.Sell)]
    [InlineData("VIIA4", "Buy", Symbol.VIIA4, OrderSide.Buy)]
    [InlineData("VIIA4", "Sell", Symbol.VIIA4, OrderSide.Sell)]
    public async Task GivenValidOrder_WhenPosting_ThenSubmitsOrderAndReturnsAcceptedWithOrderId(
        string symbol, string side, Symbol expectedSymbol, OrderSide expectedSide)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client,
            $$"""{"symbol":"{{symbol}}","side":"{{side}}","quantity":1000,"price":35.50}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        var submitted = Assert.Single(gateway.Received);
        Assert.Equal(expectedSymbol, submitted.Symbol);
        Assert.Equal(expectedSide, submitted.Side);
        Assert.Equal(1000, submitted.Quantity);
        Assert.Equal(35.50m, submitted.Price);
        Assert.NotEqual(Guid.Empty, submitted.Id);
        Assert.Equal(submitted.Id, body.GetProperty("orderId").GetGuid());
        Assert.Equal("Accepted", body.GetProperty("status").GetString());
        Assert.Equal("Order accepted successfully.", body.GetProperty("message").GetString());
        Assert.False(body.TryGetProperty("rejectionReason", out _));
    }

    [Theory]
    [InlineData(1, "0.01")]
    [InlineData(99999, "999.99")]
    [InlineData(1, "999.99")]
    [InlineData(99999, "0.01")]
    [InlineData(10, "35.5")]
    [InlineData(10, "35")]
    public async Task GivenBoundaryQuantityAndPrice_WhenPosting_ThenOrderIsSubmitted(int quantity, string price)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client,
            $$"""{"symbol":"VALE3","side":"Sell","quantity":{{quantity}},"price":{{price}}}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var submitted = Assert.Single(gateway.Received);
        Assert.Equal(quantity, submitted.Quantity);
        Assert.Equal(decimal.Parse(price, CultureInfo.InvariantCulture), submitted.Price);
    }

    [Theory]
    [InlineData("35.5000000000000000000000000000", "35.5")]
    [InlineData("1e2", "100")]
    [InlineData("3550e-2", "35.5")]
    [InlineData("0.010", "0.01")]
    public async Task GivenPriceInExactAlternativeNotation_WhenPosting_ThenSubmitsSameValue(string price, string expected)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client,
            $$"""{"symbol":"PETR4","side":"Buy","quantity":10,"price":{{price}}}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Assert.Single(gateway.Received).Price);
    }

    [Fact]
    public async Task GivenEnumNamesInDifferentCase_WhenPosting_ThenOrderIsSubmitted()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client,
            """{"symbol":"petr4","side":"sell","quantity":1,"price":1.00}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var submitted = Assert.Single(gateway.Received);
        Assert.Equal(Symbol.PETR4, submitted.Symbol);
        Assert.Equal(OrderSide.Sell, submitted.Side);
    }

    [Theory]
    [InlineData(OrderRejectionReason.ExposureLimitExceeded, "Financial exposure limit exceeded.")]
    [InlineData(OrderRejectionReason.Other, "Order rejected by the order processor.")]
    public async Task GivenGatewayRejectsOrder_WhenPosting_ThenReturns200WithRejectedStatusOrderIdAndReason(
        OrderRejectionReason reason, string expectedMessage)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Rejected, reason);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal(Assert.Single(gateway.Received).Id, body.GetProperty("orderId").GetGuid());
        Assert.Equal("Rejected", body.GetProperty("status").GetString());
        Assert.Equal(expectedMessage, body.GetProperty("message").GetString());
        Assert.Equal(reason.ToString(), body.GetProperty("rejectionReason").GetString());
    }

    [Fact]
    public async Task GivenGatewayUnavailable_WhenPosting_ThenReturns503ProblemWithoutOrderId()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Unavailable);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(503, body.GetProperty("status").GetInt32());
        Assert.Equal("Order service unavailable", body.GetProperty("title").GetString());
        Assert.Equal(
            "This submission was not sent because the order service is unavailable.",
            body.GetProperty("detail").GetString());
        Assert.False(body.TryGetProperty("orderId", out _));
    }

    [Fact]
    public async Task GivenGatewayResultUnknown_WhenPosting_ThenReturns504ProblemWithOrderId()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Unknown);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(504, body.GetProperty("status").GetInt32());
        Assert.Equal("Order result unknown", body.GetProperty("title").GetString());
        Assert.Equal(
            "No confirmation was received. The order may or may not have been processed. To resend it safely, " +
            "repeat the same request with the same Idempotency-Key.",
            body.GetProperty("detail").GetString());
        Assert.Equal(Assert.Single(gateway.Received).Id, body.GetProperty("orderId").GetGuid());
    }

    [Theory]
    [InlineData(OrderSubmissionOutcome.InProgress, 409, "Submission in progress", "SubmissionInProgress",
        "A request with the same Idempotency-Key is still being processed. This one was not sent; repeat it later.")]
    [InlineData(OrderSubmissionOutcome.IdentityConflict, 422, "Idempotency-Key already used", "IdempotencyKeyReused",
        "The Idempotency-Key belongs to an order with other data. This order was not processed.")]
    public async Task GivenKeyInConflict_WhenPosting_ThenReturnsProblemWithCode(
        OrderSubmissionOutcome outcome, int expectedStatus, string expectedTitle, string expectedCode, string expectedDetail)
    {
        using var client = OrdersApi.CreateClient(factory, new FakeOrderSubmissionGateway(outcome));

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody, Guid.NewGuid().ToString());

        Assert.Equal(expectedStatus, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(expectedStatus, body.GetProperty("status").GetInt32());
        Assert.Equal(expectedTitle, body.GetProperty("title").GetString());
        Assert.Equal(expectedDetail, body.GetProperty("detail").GetString());
        Assert.Equal(expectedCode, body.GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("orderId", out _));
    }

    [Theory]
    [InlineData("3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b")]
    [InlineData("3F2B8C1E-5D4A-4E6F-9A7B-0C1D2E3F4A5B")]
    public async Task GivenIdempotencyKey_WhenPostingTwice_ThenBothSubmissionsUseItAsTheOrderId(string key)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var first = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody, key);
        using var second = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody, key);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(Guid.Parse(key), (await ReadJsonAsync(first)).GetProperty("orderId").GetGuid());
        Assert.Equal([Guid.Parse(key), Guid.Parse(key)], gateway.Received.Select(order => order.Id));
    }

    [Fact]
    public async Task GivenNoIdempotencyKey_WhenPosting_ThenReturns400AndDoesNotSubmit()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody, keys: []);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Single(errors.EnumerateObject());
        Assert.Equal(["Idempotency-Key is required."], Messages(errors, "Idempotency-Key"));
        Assert.Empty(gateway.Received);
    }

    [Fact]
    public async Task GivenNoIdempotencyKeyAndEmptyObject_WhenPosting_ThenReturnsEveryError()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, "{}", keys: []);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal(
            ["Idempotency-Key", "price", "quantity", "side", "symbol"],
            errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Idempotency-Key is required."], Messages(errors, "Idempotency-Key"));
        Assert.Empty(gateway.Received);
    }

    [Theory]
    [InlineData("order-1")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("3f2b8c1e5d4a4e6f9a7b0c1d2e3f4a5b")]
    [InlineData("{3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b}")]
    [InlineData("\"3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b\"")]
    [InlineData("0x2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b")]
    [InlineData("3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b, 3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b")]
    [InlineData("3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b", "3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b")]
    public async Task GivenInvalidIdempotencyKey_WhenPosting_ThenReturns400AndDoesNotSubmit(params string[] keys)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody, keys);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal("Idempotency-Key", Assert.Single(errors.EnumerateObject()).Name);
        Assert.Equal([KeyInvalid], Messages(errors, "Idempotency-Key"));
        Assert.Empty(gateway.Received);
    }

    [Theory]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":0,"price":10.00}""", "quantity", QuantityRange)]
    [InlineData("""{"symbol":"ABCD3","side":"Buy","quantity":1,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    public async Task GivenInvalidKeyAndBody_WhenPosting_ThenReturnsBothErrors(
        string json, string expectedErrorKey, string expectedMessage)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, json, "order-1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal(2, errors.EnumerateObject().Count());
        Assert.Equal([KeyInvalid], Messages(errors, "Idempotency-Key"));
        Assert.Equal([expectedMessage], Messages(errors, expectedErrorKey));
        Assert.Empty(gateway.Received);
    }

    [Fact]
    public async Task GivenGatewayThrows_WhenPosting_ThenReturns500ProblemWithoutInternalDetails()
    {
        const string secret = "internal-session-detail-1234";
        var gateway = new FakeOrderSubmissionGateway(_ => throw new InvalidOperationException(secret));
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, OrdersApi.ValidBody);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secret, text);
        Assert.DoesNotContain("InvalidOperationException", text);
        Assert.DoesNotContain("   at ", text);
        Assert.DoesNotContain("orderId", text);
    }

    [Theory]
    // Value present but outside the rules (validation attribute messages).
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":0,"price":10.00}""", "quantity", QuantityRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":-1,"price":10.00}""", "quantity", QuantityRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":100000,"price":10.00}""", "quantity", QuantityRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":0}""", "price", PriceRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":-1.00}""", "price", PriceRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":1000}""", "price", PriceRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":1000.00}""", "price", PriceRange)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":0.011}""", "price", PricePrecision)]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":10.001}""", "price", PricePrecision)]
    // Empty field: missing or null.
    [InlineData("""{"side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol is required.")]
    [InlineData("""{"symbol":"PETR4","quantity":10,"price":10.00}""", "side", "Side is required.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","price":10.00}""", "quantity", "Quantity is required.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10}""", "price", "Price is required.")]
    [InlineData("""{"symbol":null,"side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol is required.")]
    [InlineData("""{"symbol":"PETR4","side":null,"quantity":10,"price":10.00}""", "side", "Side is required.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":null,"price":10.00}""", "quantity", "Quantity is required.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":null}""", "price", "Price is required.")]
    // Invalid field: value present but cannot be read as the field type.
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":1.5,"price":10.00}""", "quantity", "Quantity has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":"10","price":10.00}""", "quantity", "Quantity has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":"35.50"}""", "price", "Price has an invalid value.")]
    [InlineData("""{"symbol":"ABCD3","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":0,"side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"0","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"PETR4, VALE3","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"PETR4,VALE3","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":" PETR4","side":"Buy","quantity":10,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Hold","quantity":10,"price":10.00}""", "side", "Side has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":1,"quantity":10,"price":10.00}""", "side", "Side has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"1","quantity":10,"price":10.00}""", "side", "Side has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy, Sell","quantity":10,"price":10.00}""", "side", "Side has an invalid value.")]
    // Price not exactly representable or out of decimal range: rejected, never rounded.
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":0.0099999999999999999999999999999}""", "price", "Price has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":999.99000000000000000000000000001}""", "price", "Price has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":1e400}""", "price", "Price has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":1e-99999999999}""", "price", "Price has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":10,"price":0e99999999999}""", "price", "Price has an invalid value.")]
    // Repeated property (any casing): ambiguous, rejected.
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":100000,"quantity":1,"price":10.00}""", "quantity", "Quantity has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":1,"quantity":100000,"price":10.00}""", "quantity", "Quantity has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","Quantity":5,"quantity":1,"price":10.00}""", "quantity", "Quantity has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","symbol":"VALE3","side":"Buy","quantity":1,"price":10.00}""", "symbol", "Symbol has an invalid value.")]
    [InlineData("""{"symbol":"PETR4","side":"Buy","quantity":1,"price":10.00,"price":10.00}""", "price", "Price has an invalid value.")]
    // Whole body: malformed or wrong shape.
    [InlineData("""{"symbol":"PETR4","side":"Buy",""", "body", BodyInvalid)]
    [InlineData("""not json""", "body", BodyInvalid)]
    [InlineData("""[]""", "body", BodyInvalid)]
    // Whole body: absent.
    [InlineData("""null""", "body", BodyRequired)]
    [InlineData("", "body", BodyRequired)]
    public async Task GivenInvalidRequest_WhenPosting_ThenReturns400WithFieldErrorAndDoesNotSubmit(
        string json, string expectedErrorKey, string expectedMessage)
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(gateway.Received);
        var text = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        var error = Assert.Single(body.GetProperty("errors").EnumerateObject());
        Assert.Equal(expectedErrorKey, error.Name);
        Assert.Equal([expectedMessage], error.Value.EnumerateArray().Select(message => message.GetString()));
        Assert.DoesNotContain("System.", text);
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain("LineNumber", text);
        Assert.DoesNotContain("BytePosition", text);
    }

    [Fact]
    public async Task GivenEmptyObject_WhenPosting_ThenReturnsRequiredErrorForEveryField()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client, "{}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["price"] = "Price is required.",
                ["quantity"] = "Quantity is required.",
                ["side"] = "Side is required.",
                ["symbol"] = "Symbol is required.",
            },
            errors.EnumerateObject().ToDictionary(e => e.Name, e => Assert.Single(e.Value.EnumerateArray()).GetString()!));
        Assert.Empty(gateway.Received);
    }

    [Fact]
    public async Task GivenEmptyAndOutOfRangeFields_WhenPosting_ThenReturnsOneErrorPerField()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        using var response = await OrdersApi.PostJsonAsync(client,
            """{"symbol":null,"side":"Buy","quantity":0,"price":0.011}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal(["Symbol is required."], Messages(errors, "symbol"));
        Assert.Equal([QuantityRange], Messages(errors, "quantity"));
        Assert.Equal([PricePrecision], Messages(errors, "price"));
        Assert.False(errors.TryGetProperty("request", out _));
    }

    [Fact]
    public async Task GivenNonJsonContentType_WhenPosting_ThenReturns415AndDoesNotSubmit()
    {
        var gateway = new FakeOrderSubmissionGateway(OrderSubmissionOutcome.Accepted);
        using var client = OrdersApi.CreateClient(factory, gateway);

        var request = new HttpRequestMessage(HttpMethod.Post, OrdersApi.Route)
        {
            Content = new StringContent(OrdersApi.ValidBody),
            Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } },
        };
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(gateway.Received);
    }

    private static string[] Messages(JsonElement errors, string key) =>
        errors.GetProperty(key).EnumerateArray().Select(message => message.GetString()!).ToArray();

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
