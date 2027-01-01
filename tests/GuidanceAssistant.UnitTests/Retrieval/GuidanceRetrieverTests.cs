using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.UnitTests.Retrieval;

public sealed class GuidanceRetrieverTests : IAsyncLifetime
{
    private readonly FixedEmbeddingGenerator _model = new(1, 0);
    private readonly InMemoryCollection<string, ChunkRecord> _chunks =
        new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });

    private InMemoryCollection<string, SentenceRecord> _sentences = null!;

    private CorpusChunks _corpus = new([], "version");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _sentences = await SentenceStore.OfAsync();

    public ValueTask DisposeAsync()
    {
        _model.Dispose();
        _chunks.Dispose();
        _sentences.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// A corpus of one passage for each text, and the first sentence of each at an angle to the question.
    /// </summary>
    private async Task SentencesAsync(params (string Id, string Text, int Degrees)[] passages)
    {
        _corpus = new(
            [.. passages.Select(passage => new GuidanceChunk(passage.Id, passage.Id, passage.Id, passage.Text))],
            "version");
        await _sentences.UpsertAsync(
            passages.Select(passage => new SentenceRecord
            {
                Id = _corpus.Sentences.First(sentence => sentence.PassageId == passage.Id).Id,
                PassageId = passage.Id,
                Embedding = Vector(passage.Degrees),
            }),
            Ct);
    }

    private static float[] Vector(int degrees) =>
        [(float)Math.Cos(degrees * Math.PI / 180), (float)Math.Sin(degrees * Math.PI / 180)];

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
                Embedding = Vector(angle),
            }),
            Ct);

        return new GuidanceRetriever(_chunks, _sentences, _corpus, _model, Options.Create(options));
    }

    private static GuidanceChunk Passage(string id, string document = "doc") =>
        new(id, document, "Title", $"Text {id}");

    [Fact]
    public void The_longest_passages_are_one_for_each_place_and_the_longest_neighbours_of_TopK()
    {
        CorpusChunks corpus = new(
            [
                new("a", "one", "Title", new string('a', 50)),
                new("b", "one", "Title", new string('b', 900)),
                new("c", "one", "Title", new string('c', 60)),
                new("d", "two", "Title", new string('d', 800)),
                new("e", "two", "Title", new string('e', 40)),
                new("f", "three", "Title", new string('f', 700)),
                new("g", "four", "Title", new string('g', 600)),
            ],
            "version");

        IReadOnlyList<RetrievedChunk> longest = GuidanceRetriever.Longest(
            corpus,
            new() { TopK = 1, SentenceTopK = 1, DatedSentenceTopK = 1, NeighbourLength = 100 });

        longest.Select(chunk => chunk.Text[0]).ShouldBe(['b', 'd', 'f', 'a', 'c']);
    }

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

    [Theory]
    [InlineData(0, "50 degrees")]
    [InlineData(1, "50 degrees", "First.")]
    [InlineData(2, "50 degrees", "First.", "Second.")]
    public async Task The_nearest_sentences_bring_their_passages_after_those_found(
        int sentences,
        params string[] expected)
    {
        await SentencesAsync(("c", "Third.", 30), ("a", "First.", 10), ("b", "Second.", 20));
        GuidanceRetriever retriever = await RetrieverAsync(new() { SentenceTopK = sentences }, 50);

        IReadOnlyList<RetrievedChunk> found = await retriever.SearchAsync("a question", Ct);

        found.Select(chunk => chunk.Text).ShouldBe(expected);
        found.Skip(1).ShouldAllBe(chunk => chunk.Distance == null);
    }

    [Fact]
    public async Task A_sentence_of_a_passage_found_itself_brings_nothing_more()
    {
        await SentencesAsync(("doc#10", "First.", 10));
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10);

        (await retriever.SearchAsync("a question", Ct)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_sentence_beyond_MaxDistance_brings_nothing()
    {
        await SentencesAsync(("a", "On 5 May 2027.", 59), ("b", "Or on 5 May 2027.", 61));
        GuidanceRetriever retriever = await RetrieverAsync(new() { MaxDistance = 0.5 }, 10);

        (await retriever.SearchAsync("What is due on 5 May 2027?", Ct)).Select(chunk => chunk.Text)
            .ShouldBe(["10 degrees", "On 5 May 2027."]);
    }

    /// <summary>An ingest of another corpus can replace the sentences while a question is being answered.</summary>
    [Fact]
    public async Task A_sentence_of_a_passage_the_corpus_does_not_hold_brings_nothing()
    {
        await _sentences.UpsertAsync(
            new SentenceRecord { Id = "other#1", PassageId = "other", Embedding = Vector(0) },
            Ct);
        GuidanceRetriever retriever = await RetrieverAsync(new(), 10);

        IReadOnlyList<RetrievedChunk> found = await retriever.SearchAsync("a question", Ct);

        found.ShouldHaveSingleItem().Text.ShouldBe("10 degrees");
    }

    [Fact]
    public async Task Sentences_alone_bring_nothing_when_no_passage_is_near_enough()
    {
        await SentencesAsync(("a", "First.", 10));
        GuidanceRetriever retriever = await RetrieverAsync(new() { MaxDistance = 0.5 }, 90);

        (await retriever.SearchAsync("a question", Ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("What is due on 31 January 2027?", 2, new[] { "By 31 January 2027.", "On 31\nJanuary 2027." })]
    [InlineData("What is due on 31 January 2027?", 1, new[] { "By 31 January 2027." })]
    [InlineData("What is due on 31 January 2027?", 0, new string[0])]
    [InlineData("What is due on 31 January 2028?", 2, new string[0])]
    [InlineData("What is due in January 2027?", 2, new string[0])]
    public async Task A_date_in_the_question_brings_the_nearest_passages_that_hold_it(
        string question,
        int dated,
        string[] come)
    {
        await SentencesAsync(
            ("a", "By 31 October 2026.", 10),
            ("b", "On 31\nJanuary 2027.", 30),
            ("c", "By 31 January 2027.", 20),
            ("d", "After 31 January 2027.", 40));
        GuidanceRetriever retriever =
            await RetrieverAsync(new() { SentenceTopK = 0, DatedSentenceTopK = dated }, 50);

        (await retriever.SearchAsync(question, Ct)).Skip(1).Select(chunk => chunk.Text).ShouldBe(come);
    }

    [Fact]
    public async Task The_query_prefix_is_sent_with_the_question()
    {
        GuidanceRetriever retriever = await RetrieverAsync(new() { QueryPrefix = "Query: " }, 10);

        await retriever.SearchAsync("When is VAT due?", Ct);

        _model.Texts.ShouldBe(["Query: When is VAT due?"]);
    }
}
