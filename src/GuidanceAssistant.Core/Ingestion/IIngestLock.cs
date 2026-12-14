namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Keeps every other ingest out of a collection until it is disposed.</summary>
public interface IIngestLock : IAsyncDisposable
{
    /// <summary>To be asked before each write, because a lost connection gives the lock away without a word.</summary>
    /// <exception cref="InvalidOperationException">The lock is no longer held.</exception>
    Task EnsureHeldAsync(CancellationToken ct);
}
