namespace OrderGenerator.Application.Orders;

public static class OrderSubmissionServiceCollectionExtensions
{
    /// <summary>
    /// Registers order submission. An <see cref="IOrderSubmissionGateway"/> must be registered separately.
    /// </summary>
    public static IServiceCollection AddOrderSubmission(this IServiceCollection services)
    {
        services.AddScoped<OrderSubmissionService>();

        return services;
    }
}
