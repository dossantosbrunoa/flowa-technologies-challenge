using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OrderAccumulator.Controllers.Binding;

/// <summary>
/// Reads an optional query value given at most once: an enum only by its exact name (or its JSON name), an integer
/// only as digits. The default binders would also accept numbers for enums, any letter case, signs and lists.
/// Without the value, the parameter keeps its default.
/// </summary>
public sealed class StrictParameterModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var name = bindingContext.ModelName;
        if (!bindingContext.HttpContext.Request.Query.TryGetValue(name, out var values))
            return Task.CompletedTask;

        var type = Nullable.GetUnderlyingType(bindingContext.ModelType) ?? bindingContext.ModelType;
        if (values.Count == 1 && TryParse(type, values[0], out var value))
            bindingContext.Result = ModelBindingResult.Success(value);
        else
            bindingContext.ModelState.TryAddModelError(name, InvalidMessage(name));

        return Task.CompletedTask;
    }

    public static string InvalidMessage(string name) => $"{Label(name)} has an invalid value.";

    public static string Label(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    private static bool TryParse(Type type, string? text, out object? value)
    {
        value = null;
        if (string.IsNullOrEmpty(text))
            return false;

        if (type.IsEnum)
        {
            var field = type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(field => string.Equals(NameOf(field), text, StringComparison.Ordinal));
            value = field?.GetValue(null);
            return value is not null;
        }

        if (type == typeof(int)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            value = number;
            return true;
        }

        return false;
    }

    private static string NameOf(FieldInfo field) =>
        field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? field.Name;
}
