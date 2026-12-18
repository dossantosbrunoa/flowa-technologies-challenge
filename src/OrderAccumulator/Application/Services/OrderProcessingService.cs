using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Application.Services;

/// <inheritdoc cref="IOrderProcessingService"/>
public sealed class OrderProcessingService(
    IUnitOfWork unitOfWork,
    IOrderRepository orders,
    IFinancialExposureRepository exposures,
    TimeProvider timeProvider,
    ILogger<OrderProcessingService> logger) : IOrderProcessingService
{
    public OrderProcessingResult Process(Order order)
    {
        unitOfWork.Begin();
        var processed = orders.FindByClOrdId(order.ClOrdId);
        if (processed != null)
            return AnswerAgain(order, processed);

        var exposure = exposures.GetForUpdate(order.Symbol);
        // The same order may have been processed while this one waited for the lock.
        var processedMeanwhile = orders.FindByClOrdId(order.ClOrdId);
        if (processedMeanwhile != null)
            return AnswerAgain(order, processedMeanwhile);

        exposure.Process(order, timeProvider.GetUtcNow());
        orders.Add(order);
        if (!unitOfWork.TryCommit())
        {
            // Only possible for another symbol, as the lock covers one symbol.
            unitOfWork.Begin();
            return AnswerAgain(order, orders.FindByClOrdId(order.ClOrdId)
                ?? throw new InvalidOperationException($"Order {order.ClOrdId} was saved meanwhile but was not found."));
        }

        logger.LogInformation(
            "Order {OrderId}: decision {Decision} (reason {Reason}, {Symbol} exposure {Exposure})",
            order.ClOrdId, order.Status, Describe(order.RejectionReason), order.Symbol, exposure.CurrentExposure);
        return ToResult(order);
    }

    /// <summary>Answers with the saved decision, without counting the order again.</summary>
    private OrderProcessingResult AnswerAgain(Order order, Order processed)
    {
        unitOfWork.Rollback();
        if (!order.HasSameTerms(processed))
        {
            logger.LogWarning(
                "Order {OrderId}: not processed, its ClOrdID belongs to an order with other terms", order.ClOrdId);
            return OrderProcessingResult.IdentityConflict;
        }

        logger.LogInformation(
            "Order {OrderId}: already processed, decision {Decision} repeated (reason {Reason})",
            order.ClOrdId, processed.Status, Describe(processed.RejectionReason));
        return ToResult(processed);
    }

    private static OrderProcessingResult ToResult(Order order) =>
        order.RejectionReason != null
            ? OrderProcessingResult.Rejected(order.Id, order.RejectionReason.Value)
            : OrderProcessingResult.Accepted(order.Id);

    private static string Describe(RejectionReason? reason) => reason?.ToString() ?? "none";
}
