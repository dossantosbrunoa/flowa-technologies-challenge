using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;

namespace OrderAccumulator.Application.Services;

/// <summary>Lists the processed orders. Never changes them.</summary>
public interface IOrderHistoryService
{
    /// <summary>Returns the requested page; the page size must be one of <see cref="OrderFilter.PageSizes"/>.</summary>
    Task<OrderHistoryResult> ListAsync(OrderFilter filter, CancellationToken cancellationToken);
}
