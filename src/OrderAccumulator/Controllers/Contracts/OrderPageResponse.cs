namespace OrderAccumulator.Controllers.Contracts;

/// <summary>One page of processed orders. A page past the last one has no items.</summary>
public sealed record OrderPageResponse(
    IReadOnlyList<OrderResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);
