using System.ComponentModel.DataAnnotations;

namespace OrderGenerator.Controllers.Contracts;

/// <summary>Requires a decimal value to be an exact multiple of 0.01 (no rounding is applied).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class CentPrecisionAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is null || (value is decimal amount && decimal.Remainder(amount, 0.01m) == 0m);
}
