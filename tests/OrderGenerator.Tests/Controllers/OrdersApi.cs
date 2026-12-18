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

    public static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string json)
    {
        var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return client.PostAsync(Route, content);
    }
}
