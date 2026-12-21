using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Infrastructure.Persistence.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public const string ClOrdIdIndex = "IX_Orders_ClOrdId";
    public const string ProcessedAtIndex = "IX_Orders_ProcessedAt_Id";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders", table =>
        {
            table.HasCheckConstraint("CK_Orders_Side", "\"Side\" IN ('Buy', 'Sell')");
            table.HasCheckConstraint("CK_Orders_Quantity", "\"Quantity\" BETWEEN 1 AND 99999");
            table.HasCheckConstraint("CK_Orders_Price", "\"Price\" BETWEEN 0.01 AND 999.99");
            table.HasCheckConstraint("CK_Orders_Status", "\"Status\" IN ('Accepted', 'Rejected')");
            table.HasCheckConstraint("CK_Orders_RejectionReason", "\"RejectionReason\" IN ('ExposureLimitExceeded')");
            table.HasCheckConstraint(
                "CK_Orders_RejectionReason_Status", "(\"Status\" = 'Rejected') = (\"RejectionReason\" IS NOT NULL)");
        });
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).ValueGeneratedNever();
        builder.Property(order => order.ClOrdId);
        // Guarantees that an order received more than once, even at the same time, is counted once.
        builder.HasIndex(order => order.ClOrdId).IsUnique().HasDatabaseName(ClOrdIdIndex);
        builder.Property(order => order.Symbol).HasConversion<string>().HasMaxLength(5);
        builder.Property(order => order.Side).HasConversion<string>().HasMaxLength(10);
        builder.Property(order => order.Quantity);
        builder.Property(order => order.Price).HasPrecision(5, 2);
        builder.Property(order => order.RejectionReason).HasConversion<string>().HasMaxLength(50);
        builder.Property(order => order.SubmittedAt);

        // Null in memory until the order is processed; only processed orders can be saved.
        builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(order => order.ProcessedAt).IsRequired();
        // Serves the order list in its default sort, in both directions and with any filter; Id breaks the ties.
        // Measured with 1 million orders: the first page went from ~140 ms to under 1 ms (see docs/ARCHITECTURE.md).
        builder.HasIndex(order => new { order.ProcessedAt, order.Id }).HasDatabaseName(ProcessedAtIndex);

        builder.HasOne<FinancialExposure>()
            .WithMany()
            .HasForeignKey(order => order.Symbol)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
