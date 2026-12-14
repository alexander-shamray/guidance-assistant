using System.Data.Common;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Whether the database holds the passages of the corpus this service came with.</summary>
public sealed class CorpusReadiness(
    IIngestLog log,
    VectorStoreCollection<string, ChunkRecord> chunks,
    CorpusChunks expected)
{
    private const string Remedy = "Run `dotnet run --project src/GuidanceAssistant.Ingestion -- ingest`.";

    /// <returns>What is wrong and how to mend it, or null when nothing is.</returns>
    public async Task<string?> FindProblemAsync(CancellationToken ct)
    {
        string? held;
        try
        {
            held = await log.ReadyVersionAsync(chunks.Name, ct);
        }
        catch (Exception e) when (e is DbException || e.InnerException is DbException)
        {
            return $"The database cannot be read, or nothing was ever ingested. {Remedy}";
        }

        if (held == expected.Version)
            return null;

        return held is null
            ? $"No ingest has completed. {Remedy}"
            : $"The database holds version {held} of the passages, and this service needs {expected.Version}. {Remedy}";
    }
}
