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

    /// <summary>It asks before it stores a batch, before it deletes, and before it says that it is complete.</summary>
    [Theory]
    [InlineData(1, new[] { "Old." })]
    [InlineData(2, new[] { "New.", "Old." })]
    [InlineData(3, new[] { "New." })]
    public async Task An_ingest_that_loses_its_lock_goes_no_further(int lostAt, string[] stored)
    {
        using FixedEmbeddingGenerator model = new(1, 0);
        using InMemoryCollection<string, ChunkRecord> chunks =
            new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });
        await new Ingestor(chunks, model, new ScriptedIngestLog(() => null)).IngestAsync(Corpus("Old.\n"), Ct);
        ScriptedIngestLog log = new(() => null, lostAt);

        await Should.ThrowAsync<InvalidOperationException>(
            () => new Ingestor(chunks, model, log).IngestAsync(Corpus("New.\n"), Ct));

        log.Completed.ShouldBeFalse();
        List<ChunkRecord> held = await chunks.GetAsync(_ => true, top: 10, cancellationToken: Ct).ToListAsync(Ct);
        held.Select(record => record.Text).Order().ShouldBe(stored);
    }
}
