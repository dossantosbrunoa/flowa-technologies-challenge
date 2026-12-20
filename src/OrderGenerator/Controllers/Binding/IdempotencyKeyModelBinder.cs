using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OrderGenerator.Controllers.Binding;

/// <summary>
/// Reads the required Idempotency-Key header. The default header binder would also accept other Guid
/// formats and lists.
/// </summary>
public sealed class IdempotencyKeyModelBinder : IModelBinder
{
    public const string RequiredMessage = "Idempotency-Key is required.";

    public const string InvalidMessage =
        "Idempotency-Key must be a single non-zero UUID with hyphens and without quotes.";

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        if (!bindingContext.HttpContext.Request.Headers.TryGetValue(IdempotencyKeyAttribute.HeaderName, out var values))
            bindingContext.ModelState.TryAddModelError(IdempotencyKeyAttribute.HeaderName, RequiredMessage);
        else if (values.Count == 1 && TryParse(values[0], out var key))
            bindingContext.Result = ModelBindingResult.Success(key);
        else
            bindingContext.ModelState.TryAddModelError(IdempotencyKeyAttribute.HeaderName, InvalidMessage);

        return Task.CompletedTask;
    }

    // Guid parsing also tolerates variations such as a "0x" prefix in a group, so the text is compared.
    private static bool TryParse(string? text, out Guid key) =>
        Guid.TryParseExact(text, "D", out key)
        && key != Guid.Empty
        && string.Equals(key.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
}
