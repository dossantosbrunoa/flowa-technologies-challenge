using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrderGenerator.Controllers.Json;

/// <summary>
/// JSON rules of the public API. Applied to MVC (runtime) and to the HTTP JSON options read by the
/// OpenAPI generator, so the documented schemas match what the API accepts.
/// </summary>
public static class ApiJsonSerializerOptions
{
    public static void Apply(JsonSerializerOptions options)
    {
        // Enums only as exact names; numbers only as JSON numbers.
        options.Converters.Add(new StrictStringEnumConverter());
        options.NumberHandling = JsonNumberHandling.Strict;
        // Decimals only when represented exactly (no silent rounding).
        options.Converters.Add(new ExactDecimalConverter());
        // A repeated property is ambiguous (which value applies?); reject it.
        options.AllowDuplicateProperties = false;
    }
}
