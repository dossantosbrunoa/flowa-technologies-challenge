namespace OrderGenerator.Tests.Infrastructure.Fix;

/// <summary>
/// Holds the FIX session stores of one test. Deleting it fails on Windows if a store is still open, so
/// dispose it after the sessions.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("flowa-fix-").FullName;

    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        // WebApplicationFactory may stop the host twice at once, and the second stop returns while the first
        // is still closing the stores.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 50)
            {
                Thread.Sleep(100);
            }
        }
    }
}
