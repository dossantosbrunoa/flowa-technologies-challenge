using OrderGenerator.Application.Gateways;
using OrderGenerator.Application.Services;
using OrderGenerator.Application.Services.Interfaces;

namespace OrderGenerator.Application.Extensions;

public static class OrderSubmissionServiceCollectionExtensions
{
    /// <summary>
    /// Registers order submission. An <see cref="IOrderSubmissionGateway"/> must be registered separately.
    /// </summary>
    public static IServiceCollection AddOrderSubmission(this IServiceCollection services)
    {
        services.AddScoped<IOrderSubmissionService, OrderSubmissionService>();

        return services;
    }
}
