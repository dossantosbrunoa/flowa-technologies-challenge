using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Infrastructure.Persistence.Configurations;

public sealed class FinancialExposureConfiguration : IEntityTypeConfiguration<FinancialExposure>
{
    private static readonly DateTimeOffset SeededAt = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    public void Configure(EntityTypeBuilder<FinancialExposure> builder)
    {
        builder.ToTable("FinancialExposures", table => table.HasCheckConstraint(
            "CK_FinancialExposures_CurrentExposure",
            "\"CurrentExposure\" BETWEEN -100000000 AND 100000000"));
        builder.HasKey(exposure => exposure.Symbol);
        builder.Property(exposure => exposure.Symbol).HasConversion<string>().HasMaxLength(5);
        builder.Property(exposure => exposure.CurrentExposure).HasPrecision(11, 2);
        builder.Property(exposure => exposure.UpdatedAt);

        // Inserted once, by the migration: existing exposures are never overwritten.
        builder.HasData(Enum.GetValues<Symbol>().Select(symbol => new
        {
            Symbol = symbol,
            CurrentExposure = 0m,
            UpdatedAt = SeededAt,
        }));
    }
}
