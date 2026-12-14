namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Remembers which corpus a collection was filled from, and whether the filling finished.</summary>
public interface IIngestLog
{
    Task<Guid> StartedAsync(string collection, string corpusVersion, CancellationToken ct);

    Task CompletedAsync(Guid run, CancellationToken ct);

    /// <summary>The corpus version a collection holds, or null unless its newest run completed.</summary>
    Task<string?> ReadyVersionAsync(string collection, CancellationToken ct);
}
