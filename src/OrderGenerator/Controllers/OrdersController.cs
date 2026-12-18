using Microsoft.AspNetCore.Mvc;
using OrderGenerator.Application.Results;
using OrderGenerator.Application.Services;
using OrderGenerator.Controllers.Contracts;
using OrderGenerator.Domain.Orders;

namespace OrderGenerator.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IOrderSubmissionService submissionService) : ControllerBase
{
    private const string ProblemJson = "application/problem+json";

    [HttpPost]
    [EndpointSummary("Submit a new order")]
    [EndpointDescription("Validates a new order, sends it to the OrderAccumulator and waits for its answer. An order that would exceed the financial exposure limit of its symbol is rejected.")]
    [ProducesResponseType<CreateOrderResponse>(StatusCodes.Status200OK, "application/json",
        Description = "The order was answered: status is Accepted or Rejected. Only a rejection has rejectionReason.")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, ProblemJson,
        Description = "Invalid request. 'errors' is keyed by field (symbol, side, quantity, price): '<Field> is required.' for a missing or null field, '<Field> has an invalid value.' for a value that cannot be read, or a rule message (range, multiple of 0.01). Body-level problems use the key 'body'.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType, ProblemJson,
        Description = "The request body is not application/json.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, ProblemJson,
        Description = "Unexpected failure. The order result is not known; do not assume it was not processed.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, ProblemJson,
        Description = "The order service is unavailable. The order was not submitted.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout, ProblemJson,
        Description = "No answer was received in time; the result is unknown. Includes the 'orderId' extension. Do not resubmit blindly.")]
    public async Task<IActionResult> Create(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        // Model validation ([ApiController]) guarantees every field is present before this point.
        var result = await submissionService.SubmitAsync(
            request.Symbol!.Value, request.Side!.Value, request.Quantity!.Value, request.Price!.Value, cancellationToken);

        return result.Outcome switch
        {
            OrderSubmissionOutcome.Accepted => Ok(new CreateOrderResponse(
                result.OrderId, OrderStatus.Accepted, "Order accepted successfully.")),

            OrderSubmissionOutcome.Rejected => Ok(new CreateOrderResponse(
                result.OrderId,
                OrderStatus.Rejected,
                DescribeRejection(result.RejectionReason),
                result.RejectionReason ?? OrderRejectionReason.Other)),

            OrderSubmissionOutcome.Unavailable => ProblemResult(
                StatusCodes.Status503ServiceUnavailable,
                "Order service unavailable",
                "The order was not submitted because the order service is unavailable."),

            OrderSubmissionOutcome.Unknown => ProblemResult(
                StatusCodes.Status504GatewayTimeout,
                "Order result unknown",
                "No answer was received in time. The order may or may not have been processed; do not resubmit it without confirming its result.",
                result.OrderId),

            _ => throw new InvalidOperationException("Unsupported submission outcome."),
        };
    }

    private static string DescribeRejection(OrderRejectionReason? reason) =>
        reason == OrderRejectionReason.ExposureLimitExceeded
            ? "Financial exposure limit exceeded."
            : "Order rejected by the order processor.";

    private ObjectResult ProblemResult(int statusCode, string title, string detail, Guid? orderId = null)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(
            HttpContext, statusCode: statusCode, title: title, detail: detail);

        if (orderId != null)
        {
            problem.Extensions["orderId"] = orderId.Value;
        }

        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { ProblemJson },
        };
    }
}
