using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.UnitTests.Retrieval;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class IngestorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GuidanceCorpus Corpus(string markdown) => GuidanceCorpus.Of(
    [
        new CorpusDocument(
            new ManifestEntry(
                "vat",
                "VAT",
                new Uri("https://www.gov.uk/vat"),
                UpdatedOn: new DateOnly(2026, 4, 6),
                RetrievedOn: new DateOnly(2026, 12, 14),
                Licence: "OGL-UK-3.0",
                ContentHash: GuidanceCorpus.HashOf(markdown)),
            markdown),
    ]);

    /// <summary>
    /// It asks before it stores a batch and before it deletes, for the passages and then for their sentences, and
    /// before it says that it is complete.
    /// </summary>
    [Theory]
    [InlineData(1, new[] { "Old." }, 1)]
    [InlineData(2, new[] { "New.", "Old." }, 1)]
    [InlineData(3, new[] { "New." }, 1)]
    [InlineData(4, new[] { "New." }, 2)]
    [InlineData(5, new[] { "New." }, 1)]
    public async Task An_ingest_that_loses_its_lock_goes_no_further(int lostAt, string[] stored, int storedSentences)
    {
        using FixedEmbeddingGenerator model = new(1, 0);
        using InMemoryCollection<string, ChunkRecord> chunks =
            new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });
        using InMemoryCollection<string, SentenceRecord> sentences = await SentenceStore.OfAsync();
        await new Ingestor(chunks, sentences, model, new ScriptedIngestLog(() => null))
            .IngestAsync(Corpus("Old.\n"), Ct);
        ScriptedIngestLog log = new(() => null, lostAt);

        await Should.ThrowAsync<InvalidOperationException>(
            () => new Ingestor(chunks, sentences, model, log).IngestAsync(Corpus("New.\n"), Ct));

        log.Completed.ShouldBeFalse();
        List<ChunkRecord> held = await chunks.GetAsync(_ => true, top: 10, cancellationToken: Ct).ToListAsync(Ct);
        held.Select(record => record.Text).Order().ShouldBe(stored);
        (await sentences.GetAsync(_ => true, top: 10, cancellationToken: Ct).CountAsync(Ct)).ShouldBe(storedSentences);
    }
}
