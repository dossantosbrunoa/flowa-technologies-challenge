using OrderGenerator.Application.Gateways;

using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace OrderGenerator.Tests.Controllers;

internal static class OrdersApi
{
    public const string Route = "/api/orders";

    public const string ValidBody = """{"symbol":"PETR4","side":"Buy","quantity":1000,"price":35.50}""";

    public static HttpClient CreateClient(WebApplicationFactory<Program> factory, IOrderSubmissionGateway gateway) =>
        factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton(gateway)))
            .CreateClient();

    /// <summary>Posts a new order, with a new Idempotency-Key.</summary>
    public static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string json) =>
        PostJsonAsync(client, json, Guid.NewGuid().ToString());

    /// <summary>Each key is sent as one Idempotency-Key header; none, without the header.</summary>
    public static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string json, params string[] keys)
    {
        var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = content };
        if (keys.Length > 0)
            request.Headers.TryAddWithoutValidation("Idempotency-Key", keys);
        return client.SendAsync(request);
    }
}
