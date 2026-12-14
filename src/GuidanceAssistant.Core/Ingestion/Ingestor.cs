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
    private const int BatchSize = 32;

    private const int MostChunks = 100_000;

    /// <summary>
    /// Stores each batch as soon as it is embedded, so a run that stops half way leaves the next one only the rest.
    /// </summary>
    public async Task<IngestReport> IngestAsync(GuidanceCorpus corpus, CancellationToken ct)
    {
        Guid run = await log.StartedAsync(chunks.Name, corpus.Version, ct);
        await chunks.EnsureCollectionExistsAsync(ct);

        HashSet<string> stored = await chunks
            .GetAsync(record => record.DocumentId != "", MostChunks, cancellationToken: ct)
            .Select(record => record.Id)
            .ToHashSetAsync(cancellationToken: ct);

        List<GuidanceChunk> wanted =
            [.. corpus.Documents.SelectMany(document => MarkdownChunker.Split(document, new ChunkingOptions()))];
        List<GuidanceChunk> missing = [.. wanted.Where(chunk => !stored.Contains(chunk.Id))];

        foreach (GuidanceChunk[] batch in missing.Chunk(BatchSize))
        {
            GeneratedEmbeddings<Embedding<float>> vectors =
                await model.GenerateAsync(batch.Select(TextToEmbed), cancellationToken: ct);
            await chunks.UpsertAsync(batch.Zip(vectors, ToRecord), ct);
        }

        List<string> stale = [.. stored.Except(wanted.Select(chunk => chunk.Id))];
        if (stale.Count > 0)
            await chunks.DeleteAsync(stale, ct);

        await log.CompletedAsync(run, ct);

        return new IngestReport(missing.Count, wanted.Count - missing.Count, stale.Count);
    }

    private static string TextToEmbed(GuidanceChunk chunk) => $"{chunk.HeadingPath}\n\n{chunk.Text}";

    private static ChunkRecord ToRecord(GuidanceChunk chunk, Embedding<float> vector) => new()
    {
        Id = chunk.Id,
        DocumentId = chunk.DocumentId,
        HeadingPath = chunk.HeadingPath,
        Text = chunk.Text,
        Embedding = vector.Vector,
    };
}
