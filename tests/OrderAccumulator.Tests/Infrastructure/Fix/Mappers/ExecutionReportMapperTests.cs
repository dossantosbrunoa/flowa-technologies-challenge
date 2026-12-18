using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Fix.Mappers;
using QuickFix.Fields;

namespace OrderAccumulator.Tests.Infrastructure.Fix.Mappers;

public class ExecutionReportMapperTests
{
    private static readonly Guid OrderId = Guid.NewGuid();

    [Fact]
    public void GivenOrder_WhenMappingAccepted_ThenReportIsNewWithNothingExecuted()
    {
        var report = ExecutionReportMapper.MapAccepted(
            FixMessages.NewOrder(FixMessages.ClOrdId, "VALE3", Side.SELL, 1000m, 35.50m), OrderId);

        Assert.Equal('0', report.ExecType.Value);
        Assert.Equal('0', report.OrdStatus.Value);
        Assert.Equal(FixMessages.ClOrdId, report.ClOrdID.Value);
        Assert.Equal(OrderId.ToString(), report.OrderID.Value);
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
            FixMessages.NewOrder(), OrderId, RejectionReason.ExposureLimitExceeded);

        Assert.Equal('8', report.ExecType.Value);
        Assert.Equal('8', report.OrdStatus.Value);
        Assert.Equal(FixMessages.ClOrdId, report.ClOrdID.Value);
        Assert.Equal(OrderId.ToString(), report.OrderID.Value);
        Assert.Equal(3, report.OrdRejReason.Value);
        Assert.Equal("Financial exposure limit exceeded.", report.Text.Value);
        Assert.Equal(0m, report.LeavesQty.Value);
        Assert.Equal(0m, report.CumQty.Value);
        Assert.Equal(0m, report.AvgPx.Value);
        FixMessages.AssertValidFix44(report);
    }

    [Fact]
    public void GivenUnsupportedOrderWithoutPrice_WhenMapping_ThenReportIsRejectedWithItsReasonAndOmitsPrice()
    {
        var order = FixMessages.NewOrder(ordType: OrdType.MARKET);
        order.RemoveField(Tags.Price);

        var report = ExecutionReportMapper.MapUnsupported(order, new UnsupportedOrder(
            OrdRejReason.UNSUPPORTED_ORDER_CHARACTERISTIC, "Only limit orders are supported."));

        Assert.Equal('8', report.ExecType.Value);
        Assert.Equal(11, report.OrdRejReason.Value);
        Assert.Equal("Only limit orders are supported.", report.Text.Value);
        Assert.True(Guid.TryParse(report.OrderID.Value, out _));
        Assert.False(report.IsSetPrice());
        FixMessages.AssertValidFix44(report);
    }

    [Fact]
    public void GivenSameOrder_WhenMappingTwice_ThenOrderIdIsTheSameAndExecIdIsNew()
    {
        var order = FixMessages.NewOrder();
        var first = ExecutionReportMapper.MapAccepted(order, OrderId);
        var second = ExecutionReportMapper.MapAccepted(order, OrderId);

        Assert.Equal(first.OrderID.Value, second.OrderID.Value);
        Assert.NotEqual(first.ExecID.Value, second.ExecID.Value);
        Assert.True(Guid.TryParse(first.ExecID.Value, out _));
    }
}
