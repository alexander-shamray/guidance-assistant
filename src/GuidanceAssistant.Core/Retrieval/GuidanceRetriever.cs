using System.Linq.Expressions;
using GuidanceAssistant.Core.Ingestion;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Retrieval;

/// <summary>
/// Finds the passages nearest to a question, with those that stand beside them and those that hold a sentence near to
/// it, and none when no passage is near enough.
/// </summary>
public sealed class GuidanceRetriever(
    VectorStoreCollection<string, ChunkRecord> chunks,
    VectorStoreCollection<string, SentenceRecord> sentences,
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
        if (found.Count == 0)
            return [];

        IEnumerable<GuidanceChunk> along = found
            .SelectMany(result => corpus.Beside(result.Record.Id, settings.NeighbourLength))
            .Concat(await HoldingSentencesAsync(question, vector, settings, ct))
            .DistinctBy(chunk => chunk.Id)
            .ExceptBy(found.Select(result => result.Record.Id), chunk => chunk.Id);

        return
        [
            .. found.Select(result => new RetrievedChunk(
                result.Record.DocumentId,
                result.Record.HeadingPath,
                result.Record.Text,
                result.Score ?? throw new InvalidOperationException("The vector store returned no distance."))),
            .. along.Select(chunk => new RetrievedChunk(chunk.DocumentId, chunk.HeadingPath, chunk.Text, null)),
        ];
    }

    /// <summary>
    /// Passages at least as long together as any that <see cref="SearchAsync"/> gives: the longest in each place, and
    /// the longest neighbours. One that is long in both ways is counted twice.
    /// </summary>
    public static IReadOnlyList<RetrievedChunk> Longest(CorpusChunks corpus, RetrievalOptions settings)
    {
        IEnumerable<GuidanceChunk> passages = corpus.Chunks
            .OrderByDescending(Length)
            .Take(settings.TopK + settings.SentenceTopK + settings.DatedSentenceTopK);
        IEnumerable<GuidanceChunk> neighbours = corpus.Chunks
            .Select(chunk => corpus.Beside(chunk.Id, settings.NeighbourLength).ToList())
            .OrderByDescending(beside => beside.Sum(Length))
            .Take(settings.TopK)
            .SelectMany(beside => beside);

        return
        [
            .. passages.Concat(neighbours).Select(chunk =>
                new RetrievedChunk(chunk.DocumentId, chunk.HeadingPath, chunk.Text, null)),
        ];

        static int Length(GuidanceChunk chunk) =>
            chunk.DocumentId.Length + chunk.HeadingPath.Length + chunk.Text.Length;
    }

    private async Task<IReadOnlyList<GuidanceChunk>> HoldingSentencesAsync(
        string question,
        ReadOnlyMemory<float> vector,
        RetrievalOptions settings,
        CancellationToken ct)
    {
        List<SentenceRecord> nearest = await NearestAsync(settings.SentenceTopK, only: null);

        IReadOnlySet<DateOnly> dates = GuidanceDate.In(question);
        List<string> dated = dates.Count == 0
            ? []
            : [.. corpus.Sentences
                .Where(sentence => dates.Overlaps(GuidanceDate.In(sentence.Text)))
                .Select(sentence => sentence.Id)];
        if (dated.Count > 0)
            nearest.AddRange(await NearestAsync(settings.DatedSentenceTopK, record => dated.Contains(record.Id)));

        // An ingest of another corpus can have put in sentences of passages that this one does not hold.
        return [.. nearest.Select(record => corpus.Passage(record.PassageId)).OfType<GuidanceChunk>()];

        async Task<List<SentenceRecord>> NearestAsync(int top, Expression<Func<SentenceRecord, bool>>? only)
        {
            if (top == 0)
                return [];

            VectorSearchOptions<SentenceRecord> search =
                new() { ScoreThreshold = settings.MaxDistance, Filter = only };
            return await sentences
                .SearchAsync(vector, top, search, ct)
                .Select(result => result.Record)
                .ToListAsync(ct);
        }
    }
}
