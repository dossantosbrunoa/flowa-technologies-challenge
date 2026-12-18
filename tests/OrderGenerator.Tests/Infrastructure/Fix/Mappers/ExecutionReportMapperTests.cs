using OrderGenerator.Application.Results;
using OrderGenerator.Infrastructure.Fix.Mappers;
using QuickFix.Fields;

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
}
