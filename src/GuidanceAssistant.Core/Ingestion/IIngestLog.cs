namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Remembers which chunks a collection was filled with, and whether the filling finished.</summary>
public interface IIngestLog
{
    /// <summary>Keeps every other ingest out of a collection until it is disposed.</summary>
    /// <exception cref="InvalidOperationException">Another ingest holds it.</exception>
    Task<IAsyncDisposable> LockAsync(string collection, CancellationToken ct);

    /// <param name="version">The <see cref="CorpusChunks.Version"/> the run fills the collection with.</param>
    Task<int> StartedAsync(string collection, string version, CancellationToken ct);

    Task CompletedAsync(int run, CancellationToken ct);

    /// <summary>The version a collection holds, or null unless the last run started on it completed.</summary>
    Task<string?> ReadyVersionAsync(string collection, CancellationToken ct);
}
