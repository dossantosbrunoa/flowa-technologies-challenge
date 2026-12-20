using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OrderGenerator.Controllers.Binding;

/// <summary>Binds a <see cref="Guid"/> parameter to the required Idempotency-Key header.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class IdempotencyKeyAttribute : ModelBinderAttribute
{
    public const string HeaderName = "Idempotency-Key";

    public IdempotencyKeyAttribute()
        : base(typeof(IdempotencyKeyModelBinder))
    {
        Name = HeaderName;
        BindingSource = BindingSource.Header;
    }
}
