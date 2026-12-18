namespace OrderAccumulator.Application.Repositories;

/// <summary>
/// Transaction shared by the repositories. Without a commit, everything is rolled back when the
/// dependency scope ends.
/// </summary>
public interface IUnitOfWork
{
    void Begin();

    /// <summary>
    /// Saves and commits. Returns false, with everything rolled back, only when an order with the same
    /// ClOrdID was saved meanwhile. Any other failure throws.
    /// </summary>
    bool TryCommit();

    /// <summary>Ends the transaction discarding its changes. Another one may begin afterwards.</summary>
    void Rollback();
}
