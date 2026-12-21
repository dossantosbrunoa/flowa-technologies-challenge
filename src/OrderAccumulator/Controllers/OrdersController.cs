using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using OrderAccumulator.Application.Queries;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Controllers.Binding;
using OrderAccumulator.Controllers.Contracts;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IOrderHistoryService history) : ControllerBase
{
    public const string PageMessage = "Page must be 1 or greater.";

    /// <summary>Lists the sizes of <see cref="OrderFilter.PageSizes"/>, such as "PageSize must be 10, 20 or 50.".</summary>
    public static readonly string PageSizeMessage =
        $"PageSize must be {string.Join(", ", OrderFilter.PageSizes.SkipLast(1))} or {OrderFilter.PageSizes[^1]}.";

    private const string ProblemJson = "application/problem+json";

    /// <summary>Returns one page of the processed orders.</summary>
    [HttpGet]
    [EndpointDescription("Returns one page of the orders evaluated by the OrderAccumulator, accepted or rejected, with the totals of all pages. Filters, sort and page are applied by the database; ties are broken so that pages never overlap. Read only: orders being processed are not listed yet.")]
    [ProducesResponseType<OrderPageResponse>(StatusCodes.Status200OK, "application/json",
        Description = "The requested page. A page past the last one has no items; totalPages is 0 when no order matches.")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, ProblemJson,
        Description = "Invalid parameter. 'errors' is keyed by parameter: '<Parameter> has an invalid value.' for an unknown, repeated or empty value (names are case sensitive, numbers are not accepted for names), or the rule for page and pageSize.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, ProblemJson,
        Description = "The orders could not be read. No internal details are returned.")]
    public async Task<ActionResult<OrderPageResponse>> List(
        [StrictParameter, Description("Only orders of this symbol.")] Symbol? symbol,
        [StrictParameter, Description("Only orders of this side.")] OrderSide? side,
        [StrictParameter, Description("Only orders with this decision.")] OrderStatus? status,
        [StrictParameter, Description("Field to sort by; ties are broken by an internal identifier.")]
        OrderSortBy sortBy = OrderSortBy.ProcessedAt,
        [StrictParameter, Description("Sort direction: desc (newest or largest first) or asc.")]
        OrderSortDirection sortDirection = OrderSortDirection.Desc,
        [StrictParameter, Description("Page number, from 1.")] int page = 1,
        [StrictParameter, Description("Orders per page: 10, 20 or 50.")] int pageSize = OrderFilter.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
            ModelState.AddModelError(nameof(page), PageMessage);
        if (!OrderFilter.PageSizes.Contains(pageSize))
            ModelState.AddModelError(nameof(pageSize), PageSizeMessage);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var filter = new OrderFilter(symbol, side, status, ToSortField(sortBy), ToDirection(sortDirection), page, pageSize);
        return ToResponse(await history.ListAsync(filter, cancellationToken));
    }

    private static OrderSortField ToSortField(OrderSortBy sortBy) => sortBy switch
    {
        OrderSortBy.ProcessedAt => OrderSortField.ProcessedAt,
        OrderSortBy.Quantity => OrderSortField.Quantity,
        OrderSortBy.Price => OrderSortField.Price,
        OrderSortBy.TotalValue => OrderSortField.TotalValue,
        _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, null),
    };

    private static SortDirection ToDirection(OrderSortDirection direction) =>
        direction == OrderSortDirection.Asc ? SortDirection.Ascending : SortDirection.Descending;

    private static OrderPageResponse ToResponse(OrderHistoryResult result) => new(
        result.Items.Select(order => new OrderResponse(
                order.OrderId, order.Symbol, order.Side, order.Quantity, order.Price, order.TotalValue,
                order.ExposureImpact, order.Status, order.RejectionReason, order.SubmittedAt, order.ProcessedAt))
            .ToArray(),
        result.Page,
        result.PageSize,
        result.TotalCount,
        result.TotalPages);
}
