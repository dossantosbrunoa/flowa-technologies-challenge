using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace OrderAccumulator.Controllers.OpenApi;

/// <summary>
/// Completes the generated schemas: enums are strings with only their names (a nullable property already allows
/// null by itself), and decimals are numbers without the "double" format, because the values are exact decimals,
/// not floating point.
/// </summary>
internal sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;

        if (type.IsEnum)
        {
            schema.Type = JsonSchemaType.String;
            schema.Enum = schema.Enum?.Where(value => value is not null).ToList();
        }

        if (type == typeof(decimal))
        {
            schema.Format = null;
        }

        return Task.CompletedTask;
    }
}
