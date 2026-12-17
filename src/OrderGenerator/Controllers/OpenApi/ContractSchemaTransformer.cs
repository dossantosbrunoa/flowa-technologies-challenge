using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderGenerator.Controllers.Contracts;

namespace OrderGenerator.Controllers.OpenApi;

/// <summary>
/// Completes the generated schemas with rules the generator cannot infer:
/// enums as names (custom strict converter), decimals as numbers (custom exact converter),
/// multipleOf for <see cref="CentPrecisionAttribute"/> and a request example.
/// </summary>
internal sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
        var attributes = context.JsonPropertyInfo?.AttributeProvider;

        if (type.IsEnum)
        {
            schema.Type = JsonSchemaType.String;
            schema.Format = null;
            schema.Enum = Enum.GetNames(type).Select(name => (JsonNode)JsonValue.Create(name)).ToList();
        }

        if (type == typeof(decimal))
        {
            schema.Type = JsonSchemaType.Number;
        }

        if (attributes?.IsDefined(typeof(CentPrecisionAttribute), inherit: false) == true)
        {
            schema.MultipleOf = 0.01m;
        }

        if (type == typeof(CreateOrderRequest))
        {
            schema.Examples =
            [
                new JsonObject
                {
                    ["symbol"] = "PETR4",
                    ["side"] = "Buy",
                    ["quantity"] = 1000,
                    ["price"] = 35.50m,
                },
            ];
        }

        return Task.CompletedTask;
    }

}
