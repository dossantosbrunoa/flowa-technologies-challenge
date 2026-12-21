using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using OrderGenerator.Application.Results;
using OrderGenerator.Application.Services.Interfaces;
using OrderGenerator.Controllers.Binding;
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
    [EndpointDescription("Validates a new order, sends it to the OrderAccumulator and waits for its answer. An order that would exceed the financial exposure limit of its symbol is rejected. Repeating a request with the same Idempotency-Key and the same body never counts the order twice.")]
    [ProducesResponseType<CreateOrderResponse>(StatusCodes.Status200OK, "application/json",
        Description = "The order was answered: status is Accepted or Rejected. Only a rejection has rejectionReason.")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, ProblemJson,
        Description = "Invalid request. 'errors' is keyed by field (symbol, side, quantity, price): '<Field> is required.' for a missing or null field, '<Field> has an invalid value.' for a value that cannot be read, or a rule message (range, multiple of 0.01). Body-level problems use the key 'body', and a missing or invalid header, the key 'Idempotency-Key'.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemJson,
        Description = "A request with the same Idempotency-Key is still being processed; this one was not sent. Repeat it later. The 'code' extension is 'SubmissionInProgress'.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType, ProblemJson,
        Description = "The request body is not application/json.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemJson,
        Description = "The Idempotency-Key belongs to an order with other data; this one was not processed. The 'code' extension is 'IdempotencyKeyReused'.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, ProblemJson,
        Description = "Unexpected failure. The order result is not known; do not assume it was not processed.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, ProblemJson,
        Description = "The order service is unavailable. This submission was not sent.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout, ProblemJson,
        Description = "No answer was received in time; the result is unknown. Includes the 'orderId' extension. To resend the order safely, repeat the same request with the same Idempotency-Key.")]
    public async Task<IActionResult> Create(
        CreateOrderRequest request,
        [IdempotencyKey, Required, Description("UUID that identifies the order, with hyphens and without quotes. Generate one for each new order, and repeat it only to resend the same order.")]
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        // Model validation ([ApiController]) guarantees every field is present before this point.
        var result = await submissionService.SubmitAsync(
            idempotencyKey,
            request.Symbol!.Value,
            request.Side!.Value,
            request.Quantity!.Value,
            request.Price!.Value,
            cancellationToken);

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
                "This submission was not sent because the order service is unavailable."),

            OrderSubmissionOutcome.Unknown => ProblemResult(
                StatusCodes.Status504GatewayTimeout,
                "Order result unknown",
                "No confirmation was received. The order may or may not have been processed. To resend it safely, repeat the same request with the same Idempotency-Key.",
                ("orderId", result.OrderId)),

            OrderSubmissionOutcome.InProgress => ProblemResult(
                StatusCodes.Status409Conflict,
                "Submission in progress",
                "A request with the same Idempotency-Key is still being processed. This one was not sent; repeat it later.",
                ("code", "SubmissionInProgress")),

            OrderSubmissionOutcome.IdentityConflict => ProblemResult(
                StatusCodes.Status422UnprocessableEntity,
                "Idempotency-Key already used",
                "The Idempotency-Key belongs to an order with other data. This order was not processed.",
                ("code", "IdempotencyKeyReused")),

            _ => throw new InvalidOperationException("Unsupported submission outcome."),
        };
    }

    private static string DescribeRejection(OrderRejectionReason? reason) =>
        reason == OrderRejectionReason.ExposureLimitExceeded
            ? "Financial exposure limit exceeded."
            : "Order rejected by the order processor.";

    private ObjectResult ProblemResult(int statusCode, string title, string detail, (string Name, object Value)? extension = null)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(
            HttpContext, statusCode: statusCode, title: title, detail: detail);

        if (extension != null)
        {
            problem.Extensions[extension.Value.Name] = extension.Value.Value;
        }

        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { ProblemJson },
        };
    }
}
