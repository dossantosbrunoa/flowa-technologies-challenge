using System.Text.Json;
using System.Text.Json.Serialization;
using OrderAccumulator.Controllers.OpenApi;

namespace OrderAccumulator.Controllers.Extensions;

public static class ApiServiceCollectionExtensions
{
    /// <summary>Registers the HTTP API: controllers, JSON rules, ProblemDetails and the OpenAPI document.</summary>
    public static IServiceCollection AddOrderAccumulatorApi(this IServiceCollection services)
    {
        services.AddControllers()
            .AddJsonOptions(options => ApplyJsonRules(options.JsonSerializerOptions));
        services.AddProblemDetails();
        // The OpenAPI generator reads these options, not the MVC ones; keep them identical.
        services.ConfigureHttpJsonOptions(options => ApplyJsonRules(options.SerializerOptions));
        services.AddOpenApi(options => options.AddSchemaTransformer<ContractSchemaTransformer>());

        return services;
    }

    // Enums by name; numbers are always numbers, never strings.
    private static void ApplyJsonRules(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
