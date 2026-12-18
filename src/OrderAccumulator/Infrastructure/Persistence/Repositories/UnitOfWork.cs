using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderAccumulator.Application.Repositories;
using OrderAccumulator.Infrastructure.Persistence.Configurations;
using OrderAccumulator.Infrastructure.Persistence.Contexts;

namespace OrderAccumulator.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IUnitOfWork"/>
public sealed class UnitOfWork(OrderAccumulatorDbContext context) : IUnitOfWork
{
    public void Begin() => context.Database.BeginTransaction(IsolationLevel.ReadCommitted);

    public bool TryCommit()
    {
        try
        {
            context.SaveChanges();
        }
        catch (DbUpdateException exception) when (IsDuplicateClOrdId(exception))
        {
            Rollback();
            return false;
        }

        context.Database.CommitTransaction();
        return true;
    }

    public void Rollback()
    {
        context.Database.RollbackTransaction();
        // Otherwise the discarded changes would be seen by later queries and saved again.
        context.ChangeTracker.Clear();
    }

    private static bool IsDuplicateClOrdId(DbUpdateException exception)
    {
        var databaseError = exception.InnerException as PostgresException;
        return databaseError != null
            && databaseError.SqlState == PostgresErrorCodes.UniqueViolation
            && databaseError.ConstraintName == OrderConfiguration.ClOrdIdIndex;
    }
}
