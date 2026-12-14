using GuidanceAssistant.Core.Corpus;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Makes a collection hold exactly the chunks of a corpus, and embeds only those it does not hold yet.</summary>
public sealed class Ingestor(
    VectorStoreCollection<string, ChunkRecord> chunks,
    IEmbeddingGenerator<string, Embedding<float>> model,
    IIngestLog log)
{
    // Small, because a processor without a graphics card can need minutes for 32, and what a run that stops leaves
    // behind is whole batches.
    private const int BatchSize = 8;

    private const int MostChunks = 100_000;

    /// <summary>
    /// Stores each batch as soon as it is embedded, so a run that stops half way leaves the next one only the rest.
    /// </summary>
    public async Task<IngestReport> IngestAsync(GuidanceCorpus corpus, CancellationToken ct)
    {
        CorpusChunks wanted = CorpusChunks.Of(corpus);
        await using IIngestLock alone = await log.LockAsync(chunks.Name, ct);
        int run = await log.StartedAsync(chunks.Name, wanted.Version, ct);
        await chunks.EnsureCollectionExistsAsync(ct);

        HashSet<string> stored = await chunks
            .GetAsync(record => record.DocumentId != "", MostChunks, cancellationToken: ct)
            .Select(record => record.Id)
            .ToHashSetAsync(cancellationToken: ct);

        List<GuidanceChunk> missing = [.. wanted.Chunks.Where(chunk => !stored.Contains(chunk.Id))];

        foreach (GuidanceChunk[] batch in missing.Chunk(BatchSize))
        {
            GeneratedEmbeddings<Embedding<float>> vectors =
                await model.GenerateAsync(batch.Select(chunk => chunk.TextToEmbed), cancellationToken: ct);
            await alone.EnsureHeldAsync(ct);
            await chunks.UpsertAsync(batch.Zip(vectors, ToRecord), ct);
        }

        await alone.EnsureHeldAsync(ct);
        List<string> stale = [.. stored.Except(wanted.Chunks.Select(chunk => chunk.Id))];
        if (stale.Count > 0)
            await chunks.DeleteAsync(stale, ct);

        await alone.EnsureHeldAsync(ct);
        await log.CompletedAsync(run, ct);

        return new IngestReport(missing.Count, wanted.Chunks.Count - missing.Count, stale.Count);
    }

    private static ChunkRecord ToRecord(GuidanceChunk chunk, Embedding<float> vector) => new()
    {
        Id = chunk.Id,
        DocumentId = chunk.DocumentId,
        HeadingPath = chunk.HeadingPath,
        Text = chunk.Text,
        Embedding = vector.Vector,
    };
}
