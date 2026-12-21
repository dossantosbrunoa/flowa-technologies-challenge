using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OrderAccumulator.Controllers.Binding;

/// <summary>Binds a query parameter with <see cref="StrictParameterModelBinder"/>.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class StrictParameterAttribute : ModelBinderAttribute
{
    public StrictParameterAttribute()
        : base(typeof(StrictParameterModelBinder)) => BindingSource = BindingSource.Query;
}
