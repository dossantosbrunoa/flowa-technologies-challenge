using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrderGenerator.Controllers.Binding;

namespace OrderGenerator.Tests.Controllers.Binding;

/// <summary>The other cases are in the API tests. TestServer drops an empty header, unlike Kestrel.</summary>
public class IdempotencyKeyModelBinderTests
{
    [Fact]
    public async Task GivenEmptyHeader_WhenBinding_ThenItIsInvalidInsteadOfMissing()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["Idempotency-Key"] = "";
        var context = new DefaultModelBindingContext
        {
            ActionContext = new ActionContext { HttpContext = httpContext },
            ModelState = new ModelStateDictionary(),
        };

        await new IdempotencyKeyModelBinder().BindModelAsync(context);

        Assert.False(context.Result.IsModelSet);
        var error = Assert.Single(context.ModelState["Idempotency-Key"]!.Errors);
        Assert.Equal(
            "Idempotency-Key must be a single non-zero UUID with hyphens and without quotes.", error.ErrorMessage);
    }
}
