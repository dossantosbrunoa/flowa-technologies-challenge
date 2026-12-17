using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OrderGenerator.Controllers;

/// <summary>
/// Builds the 400 response for invalid requests with one error key per JSON field (camelCase) or "body".
/// Deserialization errors arrive keyed by JSON path ("$.symbol" for a field, "$" for the whole body)
/// or by an empty key (no body); they are rewritten with fixed messages so no deserializer detail leaks.
/// </summary>
public static class InvalidRequestResponse
{
    public const string BodyKey = "body";
    public const string BodyRequiredMessage = "The request body is required.";
    public const string BodyInvalidMessage = "The request body is invalid.";

    private const string JsonPathRoot = "$";
    private const string JsonPathFieldPrefix = "$.";

    public static IActionResult Create(ActionContext context)
    {
        var errors = new ModelStateDictionary();

        foreach (var (key, entry) in context.ModelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            if (key.Length == 0)
            {
                errors.AddModelError(BodyKey, BodyRequiredMessage);
            }
            else if (key == JsonPathRoot)
            {
                errors.AddModelError(BodyKey, BodyInvalidMessage);
            }
            else if (key.StartsWith(JsonPathFieldPrefix, StringComparison.Ordinal))
            {
                var field = key[JsonPathFieldPrefix.Length..];
                errors.AddModelError(field, $"{Label(field)} has an invalid value.");
            }
            else if (IsActionParameter(context, key))
            {
                // Implicit "the request field is required" entry; the body error above already covers it.
                continue;
            }
            else
            {
                foreach (var error in entry.Errors)
                {
                    errors.AddModelError(key, error.ErrorMessage);
                }
            }
        }

        if (errors.ErrorCount == 0)
        {
            errors.AddModelError(BodyKey, BodyInvalidMessage);
        }

        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(context.HttpContext, errors);

        return new BadRequestObjectResult(problem)
        {
            ContentTypes = { "application/problem+json" },
        };
    }

    private static bool IsActionParameter(ActionContext context, string key) =>
        context.ActionDescriptor.Parameters.Any(parameter => parameter.Name == key);

    private static string Label(string field) =>
        string.Concat(char.ToUpper(field[0], CultureInfo.InvariantCulture).ToString(), field[1..]);
}
