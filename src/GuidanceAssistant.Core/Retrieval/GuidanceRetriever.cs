using GuidanceAssistant.Core.Ingestion;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Retrieval;

/// <summary>Finds the passages nearest to a question, and none when nothing is near enough.</summary>
public sealed class GuidanceRetriever(
    VectorStoreCollection<string, ChunkRecord> chunks,
    IEmbeddingGenerator<string, Embedding<float>> model,
    IOptions<RetrievalOptions> options)
{
    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(string question, CancellationToken ct)
    {
        RetrievalOptions settings = options.Value;
        ReadOnlyMemory<float> vector =
            await model.GenerateVectorAsync($"{settings.QueryPrefix}{question}", cancellationToken: ct);

        // For a distance the store keeps the scores at or below the threshold.
        VectorSearchOptions<ChunkRecord> search = new() { ScoreThreshold = settings.MaxDistance };

        return await chunks
            .SearchAsync(vector, settings.TopK, search, ct)
            .Select(found => new RetrievedChunk(
                found.Record.DocumentId,
                found.Record.HeadingPath,
                found.Record.Text,
                found.Score ?? throw new InvalidOperationException("The vector store returned no distance.")))
            .ToListAsync(ct);
    }
}
