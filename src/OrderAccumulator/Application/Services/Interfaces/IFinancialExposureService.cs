using OrderAccumulator.Application.Results;

namespace OrderAccumulator.Application.Services.Interfaces;

/// <summary>Reads the saved financial exposure. Never changes it.</summary>
public interface IFinancialExposureService
{
    /// <summary>Returns every symbol, ordered by symbol name.</summary>
    Task<IReadOnlyList<FinancialExposureResult>> ListAsync(CancellationToken cancellationToken);
}
