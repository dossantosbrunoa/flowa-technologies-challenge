using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using OrderGenerator.Controllers.Json;
using OrderGenerator.Controllers.OpenApi;

namespace OrderGenerator.Controllers.Extensions;

public static class ApiServiceCollectionExtensions
{
    /// <summary>Registers the HTTP API: controllers, JSON contract, ProblemDetails and OpenAPI.</summary>
    public static IServiceCollection AddOrderGeneratorApi(this IServiceCollection services)
    {
        services
            .AddControllers(options =>
            {
                // Report validation errors using the JSON property names (camelCase).
                options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
            })
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create)
            .AddJsonOptions(options =>
            {
                ApiJsonSerializerOptions.Apply(options.JsonSerializerOptions);
                // Do not echo deserializer messages to clients.
                options.AllowInputFormatterExceptionMessages = false;
            });

        services.AddProblemDetails();
        // The OpenAPI generator reads these options; keep them identical to the MVC ones.
        services.ConfigureHttpJsonOptions(options => ApiJsonSerializerOptions.Apply(options.SerializerOptions));
        services.AddOpenApi(options => options
            .AddSchemaTransformer<ContractSchemaTransformer>()
            .AddDocumentTransformer<RequiredPropertiesTransformer>());

        return services;
    }
}
