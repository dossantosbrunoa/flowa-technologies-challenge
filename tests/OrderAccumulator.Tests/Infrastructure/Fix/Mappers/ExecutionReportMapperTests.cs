using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix.Fields;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Mappers;

public class ExecutionReportMapperTests
{
    [Fact]
    public void GivenOrder_WhenMappingAccepted_ThenReportIsNewWithNothingExecuted()
    {
        var report = ExecutionReportMapper.MapAccepted(
            FixMessages.NewOrder("ORDER-7", "VALE3", Side.SELL, 1000m, 35.50m));

        Assert.Equal('0', report.ExecType.Value);
        Assert.Equal('0', report.OrdStatus.Value);
        Assert.Equal("ORDER-7", report.ClOrdID.Value);
        Assert.Equal("VALE3", report.Symbol.Value);
        Assert.Equal('2', report.Side.Value);
        Assert.Equal(1000m, report.OrderQty.Value);
        Assert.Equal(35.50m, report.Price.Value);
        Assert.Equal(1000m, report.LeavesQty.Value);
        Assert.Equal(0m, report.CumQty.Value);
        Assert.Equal(0m, report.AvgPx.Value);
        Assert.False(report.IsSetOrdRejReason());
        FixMessages.AssertValidFix44(report);
    }

    [Fact]
    public void GivenOrder_WhenMappingRejected_ThenReportIsRejectedWithReasonAndNothingOpen()
    {
        var report = ExecutionReportMapper.MapRejected(
            FixMessages.NewOrder("ORDER-7"), OrdRejReason.UNKNOWN_SYMBOL, "Unknown symbol.");

        Assert.Equal('8', report.ExecType.Value);
        Assert.Equal('8', report.OrdStatus.Value);
        Assert.Equal("ORDER-7", report.ClOrdID.Value);
        Assert.Equal(1, report.OrdRejReason.Value);
        Assert.Equal("Unknown symbol.", report.Text.Value);
        Assert.Equal(0m, report.LeavesQty.Value);
        Assert.Equal(0m, report.CumQty.Value);
        Assert.Equal(0m, report.AvgPx.Value);
        FixMessages.AssertValidFix44(report);
    }

    [Fact]
    public void GivenRejectedOrderWithoutPrice_WhenMappingRejected_ThenReportOmitsIt()
    {
        var order = FixMessages.NewOrder(ordType: OrdType.MARKET);
        order.RemoveField(Tags.Price);

        var report = ExecutionReportMapper.MapRejected(
            order, OrdRejReason.UNSUPPORTED_ORDER_CHARACTERISTIC, "Only limit orders are supported.");

        Assert.False(report.IsSetPrice());
        FixMessages.AssertValidFix44(report);
    }

    [Fact]
    public void GivenSameOrder_WhenMappingTwice_ThenOrderIdAndExecIdAreAllDistinct()
    {
        var order = FixMessages.NewOrder();
        var first = ExecutionReportMapper.MapAccepted(order);
        var second = ExecutionReportMapper.MapAccepted(order);

        var ids = new[] { first.OrderID.Value, first.ExecID.Value, second.OrderID.Value, second.ExecID.Value };
        Assert.Equal(4, ids.Distinct().Count());
        Assert.All(ids, id => Assert.True(Guid.TryParse(id, out _)));
    }
}
