using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Repositories;

/// <summary>Financial exposure of each symbol. Nothing is saved by the repository itself.</summary>
public interface IFinancialExposureRepository
{
    /// <summary>
    /// Returns the exposure and keeps it locked until the current transaction ends. Other symbols are
    /// not locked.
    /// </summary>
    FinancialExposure GetForUpdate(Symbol symbol);

    /// <summary>
    /// Reads the committed exposure of every symbol, ordered by symbol name, without locking or waiting
    /// for the orders being processed.
    /// </summary>
    Task<IReadOnlyList<FinancialExposure>> ListAsync(CancellationToken cancellationToken);
}
