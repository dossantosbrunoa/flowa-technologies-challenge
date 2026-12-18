namespace OrderAccumulator.Tests.Infrastructure.Fix;

/// <summary>
/// Holds the FIX session stores of one test. Deleting it fails on Windows if a store is still open, so
/// dispose it after the sessions.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("flowa-fix-").FullName;

    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
