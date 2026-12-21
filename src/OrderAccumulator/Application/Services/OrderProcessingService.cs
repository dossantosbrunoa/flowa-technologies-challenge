using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Application.Results;
using OrderAccumulator.Application.Services.Interfaces;
using OrderAccumulator.Domain.Exposures;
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
        var exposure = exposures.GetForUpdate(order.Symbol);

        var saved = orders.FindByClOrdId(order.ClOrdId);
        if (saved != null)
            return AnswerAlreadySavedClOrdId(order, saved);

        if (!TrySaveNewOrder(order, exposure))
            return AnswerClOrdIdSavedForAnotherSymbol(order);

        logger.LogInformation(
            "Order {OrderId}: decision {Decision} (reason {Reason}, {Symbol} exposure {Exposure})",
            order.ClOrdId, order.Status, Describe(order.RejectionReason), order.Symbol, exposure.CurrentExposure);
        return ToResult(order);
    }

    private bool TrySaveNewOrder(Order order, FinancialExposure exposure)
    {
        exposure.Process(order, timeProvider.GetUtcNow());
        orders.Add(order);
        return unitOfWork.TryCommit();
    }

    private OrderProcessingResult AnswerClOrdIdSavedForAnotherSymbol(Order order)
    {
        unitOfWork.Begin();
        var saved = orders.FindByClOrdId(order.ClOrdId)
            ?? throw new InvalidOperationException($"Order {order.ClOrdId} was saved meanwhile but was not found.");
        return AnswerAlreadySavedClOrdId(order, saved);
    }

    /// <summary>Answers without counting the order again.</summary>
    private OrderProcessingResult AnswerAlreadySavedClOrdId(Order order, Order saved)
    {
        unitOfWork.Rollback();
        return order.HasSameTerms(saved) ? RepeatSavedDecision(saved) : ReportReusedClOrdId(order);
    }

    private OrderProcessingResult RepeatSavedDecision(Order saved)
    {
        logger.LogInformation(
            "Order {OrderId}: already processed, decision {Decision} repeated (reason {Reason})",
            saved.ClOrdId, saved.Status, Describe(saved.RejectionReason));
        return ToResult(saved);
    }

    private OrderProcessingResult ReportReusedClOrdId(Order order)
    {
        logger.LogWarning(
            "Order {OrderId}: not processed, its ClOrdID belongs to an order with other terms", order.ClOrdId);
        return OrderProcessingResult.IdentityConflict;
    }

    private static OrderProcessingResult ToResult(Order order) =>
        order.RejectionReason != null
            ? OrderProcessingResult.Rejected(order.Id, order.RejectionReason.Value)
            : OrderProcessingResult.Accepted(order.Id);

    private static string Describe(RejectionReason? reason) => reason?.ToString() ?? "none";
}
