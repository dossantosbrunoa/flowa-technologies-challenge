using Microsoft.Extensions.Options;
using OrderGenerator.Application.Orders;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Infrastructure.Simulation;

/// <summary>
/// Deterministic stand-in for the future FIX gateway. No order leaves the process.
/// Active only in Development; in any other environment it reports the service as unavailable.
/// </summary>
public sealed class SimulatedOrderSubmissionGateway(
    IOptions<OrderSimulationOptions> options,
    IHostEnvironment environment) : IOrderSubmissionGateway
{
    public async Task<SubmissionOutcome> SubmitAsync(Order order, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return SubmissionOutcome.Unavailable;
        }

        var settings = options.Value;
        var delay = Math.Clamp(settings.DelayMilliseconds, 0, OrderSimulationOptions.MaxDelayMilliseconds);
        if (delay > 0)
        {
            await Task.Delay(delay, cancellationToken);
        }

        return settings.Outcome?.Trim().ToUpperInvariant() switch
        {
            "ACCEPTED" => SubmissionOutcome.Accepted,
            "REJECTED" => SubmissionOutcome.Rejected,
            "TIMEOUT" => SubmissionOutcome.Unknown,
            _ => SubmissionOutcome.Unavailable,
        };
    }
}
