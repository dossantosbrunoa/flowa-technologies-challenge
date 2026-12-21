using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Results;

/// <summary>Financial exposure of a symbol and how much of its limit is in use.</summary>
public sealed record FinancialExposureResult(
    Symbol Symbol, decimal CurrentExposure, decimal Limit, decimal UtilizationPercentage);
