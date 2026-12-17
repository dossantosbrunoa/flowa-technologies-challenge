using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace OrderGenerator.Controllers.OpenApi;

/// <summary>
/// Request properties are nullable in C# only so that a missing or null field is reported per field by
/// model validation; the API still rejects null for them. Removes null from every required property.
/// Runs on the final document because the generator wraps nullable references after schema transformers.
/// </summary>
internal sealed class RequiredPropertiesTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        foreach (var schema in document.Components?.Schemas?.Values.OfType<OpenApiSchema>() ?? [])
        {
            if (schema.Required is not { Count: > 0 } required || schema.Properties is not { } properties)
            {
                continue;
            }

            foreach (var name in required)
            {
                if (properties.TryGetValue(name, out var property) && property is OpenApiSchema inline)
                {
                    properties[name] = WithoutNull(inline);
                }
            }
        }

        return Task.CompletedTask;
    }

    private static IOpenApiSchema WithoutNull(OpenApiSchema schema)
    {
        if (schema.Type is { } type)
        {
            schema.Type = type & ~JsonSchemaType.Null;
        }

        if (schema.OneOf is { Count: > 0 } alternatives)
        {
            var remaining = alternatives.Where(alternative => alternative.Type != JsonSchemaType.Null).ToList();
            // A lone reference ({"oneOf":[null, $ref]} for a nullable enum) becomes the reference itself.
            if (remaining.Count == 1 && remaining[0] is OpenApiSchemaReference reference)
            {
                return reference;
            }

            schema.OneOf = remaining;
        }

        return schema;
    }
}
