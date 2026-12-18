using Microsoft.EntityFrameworkCore;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Infrastructure.Persistence.Contexts;

public sealed class OrderAccumulatorDbContext(DbContextOptions<OrderAccumulatorDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    public DbSet<FinancialExposure> FinancialExposures => Set<FinancialExposure>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderAccumulatorDbContext).Assembly);
}
