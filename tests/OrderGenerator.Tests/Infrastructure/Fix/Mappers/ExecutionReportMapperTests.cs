using OrderGenerator.Application.Results;
using OrderGenerator.Infrastructure.Fix.Mappers;
using QuickFix.Fields;

namespace OrderGenerator.Tests.Infrastructure.Fix.Mappers;

public class ExecutionReportMapperTests
{
    private static readonly Guid OrderId = Guid.NewGuid();

    [Theory]
    [InlineData(ExecType.NEW, OrdStatus.NEW, OrderSubmissionOutcome.Accepted)]
    [InlineData(ExecType.REJECTED, OrdStatus.REJECTED, OrderSubmissionOutcome.Rejected)]
    public void GivenConsistentReport_WhenMapping_ThenReturnsOrderIdAndOutcome(
        char execType, char ordStatus, OrderSubmissionOutcome expected)
    {
        var mapped = ExecutionReportMapper.TryMap(
            FixMessages.Report(OrderId.ToString(), execType, ordStatus), out var orderId, out var outcome);

        Assert.True(mapped);
        Assert.Equal(OrderId, orderId);
        Assert.Equal(expected, outcome);
    }

    [Theory]
    [InlineData(ExecType.NEW, OrdStatus.REJECTED)]
    [InlineData(ExecType.REJECTED, OrdStatus.NEW)]
    [InlineData(ExecType.PENDING_NEW, OrdStatus.PENDING_NEW)]
    [InlineData(ExecType.TRADE, OrdStatus.FILLED)]
    public void GivenOtherState_WhenMapping_ThenNoResultIsAssumed(char execType, char ordStatus)
    {
        var mapped = ExecutionReportMapper.TryMap(
            FixMessages.Report(OrderId.ToString(), execType, ordStatus), out _, out var outcome);

        Assert.False(mapped);
        Assert.Equal(OrderSubmissionOutcome.Unknown, outcome);
    }

    [Fact]
    public void GivenClOrdIdMissingOrNotAGuid_WhenMapping_ThenReportIsNotMapped()
    {
        var withoutId = FixMessages.Report(OrderId.ToString());
        withoutId.RemoveField(Tags.ClOrdID);

        Assert.False(ExecutionReportMapper.TryMap(withoutId, out _, out _));
        Assert.False(ExecutionReportMapper.TryMap(FixMessages.Report("ORDER-1"), out _, out _));
    }
}
