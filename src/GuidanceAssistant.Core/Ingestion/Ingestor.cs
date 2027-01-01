using System.Linq.Expressions;
using GuidanceAssistant.Core.Corpus;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>
/// Makes the collections hold exactly the chunks of a corpus and their sentences, and embeds only those they do not
/// hold yet.
/// </summary>
public sealed class Ingestor(
    VectorStoreCollection<string, ChunkRecord> chunks,
    VectorStoreCollection<string, SentenceRecord> sentences,
    IEmbeddingGenerator<string, Embedding<float>> model,
    IIngestLog log)
{
    // Small, because a processor without a graphics card can need minutes for 32, and what a run that stops leaves
    // behind is whole batches.
    private const int BatchSize = 8;

    private const int MostRecords = 100_000;

    /// <summary>
    /// Stores each batch as soon as it is embedded, so a run that stops half way leaves the next one only the rest.
    /// </summary>
    public async Task<IngestReport> IngestAsync(GuidanceCorpus corpus, CancellationToken ct)
    {
        CorpusChunks wanted = CorpusChunks.Of(corpus);
        await using IIngestLock alone = await log.LockAsync(chunks.Name, ct);
        int run = await log.StartedAsync(chunks.Name, wanted.Version, ct);

        IngestReport passages = await FillAsync(
            chunks,
            await StoredAsync(chunks, record => record.DocumentId != "", record => record.Id, ct),
            [.. wanted.Chunks.Select(chunk => new Wanted<ChunkRecord>(
                chunk.Id,
                chunk.TextToEmbed,
                vector => ToRecord(chunk, vector)))],
            alone,
            ct);
        IngestReport parts = await FillAsync(
            sentences,
            await StoredAsync(sentences, record => record.PassageId != "", record => record.Id, ct),
            [.. wanted.Sentences.Select(sentence => new Wanted<SentenceRecord>(
                sentence.Id,
                sentence.Text,
                vector => ToRecord(sentence, vector)))],
            alone,
            ct);

        await alone.EnsureHeldAsync(ct);
        await log.CompletedAsync(run, ct);

        return new IngestReport(
            passages.Embedded + parts.Embedded,
            passages.Unchanged + parts.Unchanged,
            passages.Deleted + parts.Deleted);
    }

    private static async Task<HashSet<string>> StoredAsync<TRecord>(
        VectorStoreCollection<string, TRecord> collection,
        Expression<Func<TRecord, bool>> all,
        Func<TRecord, string> idOf,
        CancellationToken ct)
        where TRecord : class
    {
        await collection.EnsureCollectionExistsAsync(ct);
        return await collection
            .GetAsync(all, MostRecords, cancellationToken: ct)
            .Select(idOf)
            .ToHashSetAsync(cancellationToken: ct);
    }

    private async Task<IngestReport> FillAsync<TRecord>(
        VectorStoreCollection<string, TRecord> collection,
        HashSet<string> stored,
        List<Wanted<TRecord>> wanted,
        IIngestLock alone,
        CancellationToken ct)
        where TRecord : class
    {
        List<Wanted<TRecord>> missing = [.. wanted.Where(item => !stored.Contains(item.Id))];
        foreach (Wanted<TRecord>[] batch in missing.Chunk(BatchSize))
        {
            GeneratedEmbeddings<Embedding<float>> vectors =
                await model.GenerateAsync(batch.Select(item => item.TextToEmbed), cancellationToken: ct);
            await alone.EnsureHeldAsync(ct);
            await collection.UpsertAsync(batch.Zip(vectors, (item, vector) => item.ToRecord(vector)), ct);
        }

        await alone.EnsureHeldAsync(ct);
        List<string> stale = [.. stored.Except(wanted.Select(item => item.Id))];
        if (stale.Count > 0)
            await collection.DeleteAsync(stale, ct);

        return new IngestReport(missing.Count, wanted.Count - missing.Count, stale.Count);
    }

    private static ChunkRecord ToRecord(GuidanceChunk chunk, Embedding<float> vector) => new()
    {
        Id = chunk.Id,
        DocumentId = chunk.DocumentId,
        HeadingPath = chunk.HeadingPath,
        Text = chunk.Text,
        Embedding = vector.Vector,
    };

    private static SentenceRecord ToRecord(PassageSentence sentence, Embedding<float> vector) => new()
    {
        Id = sentence.Id,
        PassageId = sentence.PassageId,
        Embedding = vector.Vector,
    };

    private sealed record Wanted<TRecord>(string Id, string TextToEmbed, Func<Embedding<float>, TRecord> ToRecord);
}
