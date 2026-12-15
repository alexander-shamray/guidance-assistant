using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.UnitTests.Retrieval;

public sealed class GuidanceRetrieverTests : IDisposable
{
    private readonly FixedEmbeddingGenerator _model = new(1, 0);
    private readonly InMemoryCollection<string, ChunkRecord> _chunks =
        new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });

    private CorpusChunks _corpus = new([], "version");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _model.Dispose();
        _chunks.Dispose();
    }

    /// <summary>Stores chunks at angles to the question, whose vector lies at zero degrees.</summary>
    private async Task<GuidanceRetriever> RetrieverAsync(RetrievalOptions options, params int[] degrees)
    {
        await _chunks.EnsureCollectionExistsAsync(Ct);
        await _chunks.UpsertAsync(
            degrees.Select(angle => new ChunkRecord
            {
                Id = $"doc#{angle}",
                DocumentId = "doc",
                HeadingPath = "Title > Heading",
                Text = $"{angle} degrees",
                Embedding = new[] { (float)Math.Cos(angle * Math.PI / 180), (float)Math.Sin(angle * Math.PI / 180) },
            }),
            Ct);

        return new GuidanceRetriever(_chunks, _corpus, _model, Options.Create(options));
    }

    private static GuidanceChunk Passage(string id, string document = "doc") =>
        new(id, document, "Title", $"Text {id}");

    [Fact]
    public async Task At_most_TopK_chunks_come_back_nearest_first()
    {
        GuidanceRetriever retriever = await RetrieverAsync(new() { TopK = 3, MaxDistance = 2 }, 80, 10, 40, 20, 60);

        IReadOnlyList<RetrievedChunk> found = await retriever.SearchAsync("a question", Ct);

        found.Select(chunk => chunk.Text).ShouldBe(["10 degrees", "20 degrees", "40 degrees"]);
        found[0].DocumentId.ShouldBe("doc");
        found[0].HeadingPath.ShouldBe("Title > Heading");
        found[0].Distance.ShouldNotBeNull().ShouldBe(1 - Math.Cos(10 * Math.PI / 180), tolerance: 0.0001);
    }

    [Fact]
    public async Task A_chunk_beyond_MaxDistance_is_left_out()
    {
        GuidanceRetriever retriever = await RetrieverAsync(new() { TopK = 5, MaxDistance = 0.5 }, 10, 59, 61, 90);

        IReadOnlyList<RetrievedChunk> found = await retriever.SearchAsync("a question", Ct);

        found.Select(chunk => chunk.Text).ShouldBe(["10 degrees", "59 degrees"]);
    }

    [Fact]
    public async Task The_passages_beside_a_found_one_follow_those_that_were_found()
    {
        _corpus = new(
            [
                Passage("before"),
                Passage("doc#20"),
                Passage("between"),
                Passage("doc#10"),
                Passage("after"),
                Passage("far"),
            ],
            "version");
        GuidanceRetriever retriever = await RetrieverAsync(new() { TopK = 2 }, 10, 20, 30);

        IReadOnlyList<RetrievedChunk> found = await retriever.SearchAsync("a question", Ct);

        found.Select(chunk => chunk.Text)
            .ShouldBe(["10 degrees", "20 degrees", "Text between", "Text after", "Text before"]);
        found.Select(chunk => chunk.Distance is null).ShouldBe([false, false, true, true, true]);
    }

    [Fact]
    public async Task A_passage_that_was_found_itself_does_not_come_twice()
    {
        _corpus = new([Passage("doc#20"), Passage("doc#10")], "version");
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10, 20);

        (await retriever.SearchAsync("a question", Ct)).Select(chunk => chunk.Text)
            .ShouldBe(["10 degrees", "20 degrees"]);
    }

    [Fact]
    public async Task The_text_that_opens_a_page_is_beside_its_first_section()
    {
        _corpus = new([Passage("1"), Passage("doc#10") with { HeadingPath = "Title > Deadlines" }], "version");
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10);

        (await retriever.SearchAsync("a question", Ct)).Select(chunk => chunk.Text)
            .ShouldBe(["10 degrees", "Text 1"]);
    }

    [Fact]
    public async Task A_passage_of_another_document_is_beside_nothing()
    {
        _corpus = new([Passage("last", "one"), Passage("doc#10"), Passage("first", "two")], "version");
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10);

        (await retriever.SearchAsync("a question", Ct)).Select(chunk => chunk.Text).ShouldBe(["10 degrees"]);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public async Task Only_a_short_section_comes_along(int longest, bool comes)
    {
        _corpus = new([Passage("1"), Passage("doc#10"), Passage("2")], "version");
        GuidanceRetriever retriever = await RetrieverAsync(new() { NeighbourLength = longest }, 10);

        (await retriever.SearchAsync("a question", Ct)).Select(chunk => chunk.Text)
            .ShouldBe(comes ? ["10 degrees", "Text 1", "Text 2"] : ["10 degrees"]);
    }

    [Theory]
    [InlineData("Page > Deadlines > Paper", true)]
    [InlineData("Page > Deadlines", false)]
    [InlineData("Page > Penalties > Paper", false)]
    public async Task Only_a_section_under_the_same_heading_comes_along(string headings, bool comes)
    {
        _corpus = new(
            [
                Passage("doc#10") with { HeadingPath = "Page > Deadlines > Online" },
                Passage("1") with { HeadingPath = headings },
            ],
            "version");
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10);

        (await retriever.SearchAsync("a question", Ct)).Count.ShouldBe(comes ? 2 : 1);
    }

    [Fact]
    public async Task The_query_prefix_is_sent_with_the_question()
    {
        GuidanceRetriever retriever = await RetrieverAsync(new() { QueryPrefix = "Query: " }, 10);

        await retriever.SearchAsync("When is VAT due?", Ct);

        _model.Texts.ShouldBe(["Query: When is VAT due?"]);
    }
}
