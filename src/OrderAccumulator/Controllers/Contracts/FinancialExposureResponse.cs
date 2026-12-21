using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Controllers.Contracts;

/// <summary>
/// Financial exposure of a symbol, negative when the accepted sells exceed the buys.
/// <see cref="UtilizationPercentage"/> goes from 0 to 100 and is not rounded.
/// </summary>
public sealed record FinancialExposureResponse(
    Symbol Symbol, decimal CurrentExposure, decimal Limit, decimal UtilizationPercentage);
