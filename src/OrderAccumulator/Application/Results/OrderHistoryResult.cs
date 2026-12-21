namespace OrderAccumulator.Application.Results;

/// <summary>One page of processed orders and the totals of all pages.</summary>
public sealed record OrderHistoryResult(
    IReadOnlyList<OrderHistoryItemResult> Items, int Page, int PageSize, int TotalCount, int TotalPages);
