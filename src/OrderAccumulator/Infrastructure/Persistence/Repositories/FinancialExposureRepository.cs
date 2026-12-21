using Microsoft.EntityFrameworkCore;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Domain.Exposures;
using OrderAccumulator.Domain.Orders;
using OrderAccumulator.Infrastructure.Persistence.Contexts;

namespace OrderAccumulator.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IFinancialExposureRepository"/>
public sealed class FinancialExposureRepository(OrderAccumulatorDbContext context) : IFinancialExposureRepository
{
    public FinancialExposure GetForUpdate(Symbol symbol)
    {
        // Outside a transaction the lock would be released as soon as the query ends.
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Locking an exposure requires a transaction.");

        var key = symbol.ToString();
        // EF Core has no LINQ equivalent for FOR UPDATE.
        return context.FinancialExposures
            .FromSql($"""SELECT * FROM "FinancialExposures" WHERE "Symbol" = {key} FOR UPDATE""")
            .Single();
    }

    public async Task<IReadOnlyList<FinancialExposure>> ListAsync(CancellationToken cancellationToken) =>
        await context.FinancialExposures
            .AsNoTracking()
            .OrderBy(exposure => exposure.Symbol)
            .ToListAsync(cancellationToken);
}
