using OrderGenerator.Application.Results;
using OrderGenerator.Domain.Orders;
using OrderGenerator.Infrastructure.Fix.Mappers;
using QuickFix.Fields;
using Symbol = OrderGenerator.Domain.Orders.Symbol;

namespace OrderGenerator.Tests.Infrastructure.Fix.Mappers;

public class ExecutionReportMapperTests
{
    private static readonly Guid OrderId = Guid.NewGuid();

    [Theory]
    [InlineData(ExecType.NEW, OrdStatus.NEW, null, OrderSubmissionOutcome.Accepted, null)]
    [InlineData(ExecType.REJECTED, OrdStatus.REJECTED, OrdRejReason.ORDER_EXCEEDS_LIMIT,
        OrderSubmissionOutcome.Rejected, OrderRejectionReason.ExposureLimitExceeded)]
    [InlineData(ExecType.REJECTED, OrdStatus.REJECTED, OrdRejReason.UNKNOWN_SYMBOL,
        OrderSubmissionOutcome.Rejected, OrderRejectionReason.Other)]
    [InlineData(ExecType.REJECTED, OrdStatus.REJECTED, null,
        OrderSubmissionOutcome.Rejected, OrderRejectionReason.Other)]
    public void GivenConsistentReport_WhenMapping_ThenReturnsOrderIdOutcomeAndReason(
        char execType, char ordStatus, int? ordRejReason,
        OrderSubmissionOutcome expectedOutcome, OrderRejectionReason? expectedReason)
    {
        var mapped = ExecutionReportMapper.TryMap(
            FixMessages.Report(OrderId.ToString(), execType, ordStatus, ordRejReason), out var result);

        Assert.True(mapped);
        Assert.Equal(new OrderSubmissionResult(OrderId, expectedOutcome, expectedReason), result);
    }

    [Theory]
    [InlineData(ExecType.NEW, OrdStatus.REJECTED)]
    [InlineData(ExecType.REJECTED, OrdStatus.NEW)]
    [InlineData(ExecType.PENDING_NEW, OrdStatus.PENDING_NEW)]
    [InlineData(ExecType.TRADE, OrdStatus.FILLED)]
    public void GivenOtherState_WhenMapping_ThenNoResultIsAssumed(char execType, char ordStatus)
    {
        var mapped = ExecutionReportMapper.TryMap(
            FixMessages.Report(OrderId.ToString(), execType, ordStatus), out var result);

        Assert.False(mapped);
        Assert.Null(result);
    }

    [Fact]
    public void GivenClOrdIdMissingOrNotAGuid_WhenMapping_ThenReportIsNotMapped()
    {
        var withoutId = FixMessages.Report(OrderId.ToString());
        withoutId.RemoveField(Tags.ClOrdID);

        Assert.False(ExecutionReportMapper.TryMap(withoutId, out _));
        Assert.False(ExecutionReportMapper.TryMap(FixMessages.Report("ORDER-1"), out _));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(Tags.Price, "35.5", true)]
    [InlineData(Tags.Symbol, "VALE3", false)]
    [InlineData(Tags.Side, "2", false)]
    [InlineData(Tags.OrderQty, "200", false)]
    [InlineData(Tags.Price, "35.51", false)]
    [InlineData(Tags.Symbol, null, false)]
    [InlineData(Tags.Side, null, false)]
    [InlineData(Tags.OrderQty, null, false)]
    [InlineData(Tags.Price, null, false)]
    public void GivenReport_WhenComparingTerms_ThenEveryTermMustBePresentAndEqual(int? tag, string? value, bool expected)
    {
        var order = NewOrderSingleMapper.Map(new Order(OrderId, Symbol.PETR4, OrderSide.Buy, 100, 35.50m));
        var report = FixMessages.Report(OrderId.ToString());
        if (tag != null && value != null)
            report.SetField(new StringField(tag.Value, value));
        else if (tag != null)
            report.RemoveField(tag.Value);

        Assert.Equal(expected, ExecutionReportMapper.HasTermsOf(report, order));
    }
}
