using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;

namespace OrderAccumulator.Infrastructure.Persistence.Contexts;

public sealed class OrderAccumulatorDbContext(DbContextOptions<OrderAccumulatorDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    public DbSet<FinancialExposure> FinancialExposures => Set<FinancialExposure>();

    /// <summary>
    /// Price × quantity computed by the database, to sort or filter orders. Written in LINQ, the product would convert
    /// the quantity to the price column type (numeric(5,2)) and overflow from 1,000 on. The translation has no type
    /// mapping, so it must not be selected as a value: read <see cref="Order.TotalValue"/> instead.
    /// </summary>
    public static decimal TotalValue(decimal price, int quantity) =>
        throw new NotSupportedException("Only for queries translated by the database.");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderAccumulatorDbContext).Assembly);
        modelBuilder.HasDbFunction(typeof(OrderAccumulatorDbContext).GetMethod(nameof(TotalValue))!)
            .HasTranslation(arguments => new SqlBinaryExpression(
                ExpressionType.Multiply, arguments[0], arguments[1], typeof(decimal), typeMapping: null));
    }
}
