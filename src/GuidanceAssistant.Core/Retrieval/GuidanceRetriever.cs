using GuidanceAssistant.Core.Ingestion;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Retrieval;

/// <summary>
/// Finds the passages nearest to a question with those that stand beside them, and none when nothing is near enough.
/// </summary>
public sealed class GuidanceRetriever(
    VectorStoreCollection<string, ChunkRecord> chunks,
    CorpusChunks corpus,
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

        List<VectorSearchResult<ChunkRecord>> found = await chunks
            .SearchAsync(vector, settings.TopK, search, ct)
            .ToListAsync(ct);
        IEnumerable<GuidanceChunk> beside = found
            .SelectMany(result => corpus.Beside(result.Record.Id, settings.NeighbourLength))
            .DistinctBy(chunk => chunk.Id)
            .ExceptBy(found.Select(result => result.Record.Id), chunk => chunk.Id);

        return
        [
            .. found.Select(result => new RetrievedChunk(
                result.Record.DocumentId,
                result.Record.HeadingPath,
                result.Record.Text,
                result.Score ?? throw new InvalidOperationException("The vector store returned no distance."))),
            .. beside.Select(chunk => new RetrievedChunk(chunk.DocumentId, chunk.HeadingPath, chunk.Text, null)),
        ];
    }
}
