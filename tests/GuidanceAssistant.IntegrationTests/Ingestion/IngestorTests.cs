using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Infrastructure;
using GuidanceAssistant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace GuidanceAssistant.IntegrationTests.Ingestion;

public sealed class IngestorTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Dimensions = 1024;

    private readonly FakeEmbeddingGenerator _model = new(Dimensions);
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Ingestor Ingestor => _scope.ServiceProvider.GetRequiredService<Ingestor>();

    private GuidanceDbContext Database => _scope.ServiceProvider.GetRequiredService<GuidanceDbContext>();

    private IIngestLog Log => _scope.ServiceProvider.GetRequiredService<IIngestLog>();

    private VectorStoreCollection<string, ChunkRecord> Chunks =>
        _scope.ServiceProvider.GetRequiredService<VectorStoreCollection<string, ChunkRecord>>();

    public async ValueTask InitializeAsync()
    {
        _services = Services(_model);
        _scope = _services.CreateAsyncScope();
        await _scope.ServiceProvider.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
        _model.Dispose();
    }

    private ServiceProvider Services(FakeEmbeddingGenerator model)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Guidance"] = sql.NewDatabase(),
                ["Models:Embedding:Endpoint"] = "http://127.0.0.1:1/v1",
                ["Models:Embedding:ApiKey"] = "none",
                ["Models:Embedding:Model"] = "Fake-Embedding:0.6b",
                ["Models:Embedding:Dimensions"] = $"{Dimensions}",
            })
            .Build();

        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddGuidanceInfrastructure(configuration)
            .AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
                new SizedEmbeddingGenerator(model, Dimensions))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static string Sections(int count) =>
        string.Concat(Enumerable.Range(1, count).Select(n => $"## Section {n}\n\nText of section {n}.\n\n"));

    private async Task<List<ChunkRecord>> StoredAsync() =>
        await Chunks.GetAsync(record => record.DocumentId != "", top: 1000, cancellationToken: Ct).ToListAsync(Ct);

    [Fact]
    public async Task A_chunk_is_embedded_with_its_headings_and_stored_with_its_text()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("vat", "## When\n\nAt £90,000.\n")), Ct);

        _model.Texts.ShouldBe(["Title of vat > When\n\nAt £90,000.", "At £90,000."]);
        ChunkRecord stored = (await StoredAsync()).Single();
        stored.DocumentId.ShouldBe("vat");
        stored.HeadingPath.ShouldBe("Title of vat > When");
        stored.Text.ShouldBe("At £90,000.");
        Chunks.Name.ShouldStartWith("chunks_fake_embedding_0_6b_1024_");
    }

    [Fact]
    public async Task A_second_ingest_embeds_nothing()
    {
        GuidanceCorpus corpus = TestCorpus.Of(("a", Sections(40)), ("b", Sections(3)));

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 86, Unchanged: 0, Deleted: 0));
        int calls = _model.Calls;

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 0, Unchanged: 86, Deleted: 0));
        _model.Calls.ShouldBe(calls);
    }

    [Fact]
    public async Task A_changed_section_embeds_only_its_own_chunks_and_deletes_the_old_ones()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("a", "## One\n\nFirst.\n\n## Two\n\nSecond.\n")), Ct);
        _model.Texts.Clear();

        IngestReport report = await Ingestor.IngestAsync(
            TestCorpus.Of(("a", "## One\n\nFirst.\n\n## Two\n\nSecond, changed.\n")),
            Ct);

        report.ShouldBe(new IngestReport(Embedded: 2, Unchanged: 2, Deleted: 2));
        _model.Texts.ShouldBe(["Title of a > Two\n\nSecond, changed.", "Second, changed."]);
        (await StoredAsync()).Select(record => record.Text).ShouldBe(["First.", "Second, changed."], ignoreOrder: true);
    }

    [Fact]
    public async Task A_run_stopped_half_way_is_not_ready_and_the_next_run_embeds_only_the_rest()
    {
        GuidanceCorpus corpus = TestCorpus.Of(("a", Sections(40)));
        _model.FailingCall = 5;

        await Should.ThrowAsync<HttpRequestException>(() => Ingestor.IngestAsync(corpus, Ct));

        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 48, Unchanged: 32, Deleted: 0));
        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBe(CorpusChunks.Of(corpus).Version);
    }

    [Fact]
    public async Task A_run_stopped_between_the_passages_and_their_sentences_is_not_ready()
    {
        GuidanceCorpus corpus = TestCorpus.Of(("a", Sections(8)));
        _model.FailingCall = 2;

        await Should.ThrowAsync<HttpRequestException>(() => Ingestor.IngestAsync(corpus, Ct));

        (await StoredAsync()).Count.ShouldBe(8);
        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_run_that_fails_after_a_complete_one_is_not_ready()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(1))), Ct);
        _model.FailingCall = _model.Calls + 1;

        await Should.ThrowAsync<HttpRequestException>(
            async () => await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(2))), Ct));

        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_second_ingest_at_the_same_time_is_refused_and_changes_nothing()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(1))), Ct);
        await using (await Log.LockAsync(Chunks.Name, Ct))
        {
            GuidanceCorpus other = TestCorpus.Of(("a", Sections(2)));

            (await Should.ThrowAsync<InvalidOperationException>(() => Ingestor.IngestAsync(other, Ct)))
                .Message.ShouldContain("another ingest", Case.Insensitive);
        }

        (await StoredAsync()).Count.ShouldBe(1);
        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldNotBeNull();
        (await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(2))), Ct)).Embedded.ShouldBe(2);
    }

    [Fact]
    public async Task An_ingest_that_loses_its_lock_stops_and_is_not_ready()
    {
        _model.During = async call =>
        {
            if (call == 2)
                await EndTheSessionThatHoldsTheLockAsync();
        };

        (await Should.ThrowAsync<InvalidOperationException>(
            () => Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(40))), Ct)))
            .Message.ShouldContain("lock");

        (await StoredAsync()).Count.ShouldBe(8);
        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();
    }

    private async Task EndTheSessionThatHoldsTheLockAsync()
    {
        int session = await Database.Database
            .SqlQuery<int>(
                $"""
                SELECT request_session_id AS Value FROM sys.dm_tran_locks
                WHERE resource_type = 'APPLICATION' AND resource_database_id = DB_ID()
                """)
            .SingleAsync(Ct);

        // KILL takes no parameter, and the number is the server's own.
#pragma warning disable EF1002
        await Database.Database.ExecuteSqlRawAsync($"KILL {session}", Ct);
#pragma warning restore EF1002
    }

    [Fact]
    public async Task The_newest_run_is_the_last_one_started_whatever_the_clock_said()
    {
        int first = await Log.StartedAsync("c", "version-one", Ct);
        await Log.CompletedAsync(first, Ct);
        await Database.IngestRuns.ExecuteUpdateAsync(
            set => set.SetProperty(run => run.StartedAt, run => run.StartedAt.AddDays(1)),
            Ct);

        await Log.StartedAsync("c", "version-two", Ct);

        (await Log.ReadyVersionAsync("c", Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Another_collection_is_not_ready()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(1))), Ct);

        (await Log.ReadyVersionAsync("chunks_another_model", Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_vector_of_another_size_stops_the_ingest()
    {
        using FakeEmbeddingGenerator other = new(768);
        await using ServiceProvider services = Services(other);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(Ct);
        GuidanceCorpus corpus = TestCorpus.Of(("a", Sections(1)));

        EmbeddingMismatchException failure = await Should.ThrowAsync<EmbeddingMismatchException>(
            () => scope.ServiceProvider.GetRequiredService<Ingestor>().IngestAsync(corpus, Ct));

        failure.Message.ShouldContain("768");
        failure.Message.ShouldContain("1024");
    }

    [Theory]
    [InlineData(768, 1)]
    [InlineData(1024, 2)]
    public async Task The_registered_model_client_refuses_vectors_of_another_size_or_number(int size, int count)
    {
        using WireMockServer server = LoopbackServer.Start();
        server
            .Given(Request.Create().WithPath("/v1/embeddings"))
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBodyAsJson(new
            {
                @object = "list",
                model = "another",
                data = Enumerable.Range(0, count).Select(index => new { index, embedding = new float[size] }),
                usage = new { prompt_tokens = 1, total_tokens = 1 },
            }));
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Guidance"] = "Server=127.0.0.1,1",
                ["Models:Embedding:Endpoint"] = $"{server.Url}/v1",
                ["Models:Embedding:ApiKey"] = "none",
                ["Models:Embedding:Model"] = "expected",
            })
            .Build();
        await using ServiceProvider services =
            new ServiceCollection().AddGuidanceInfrastructure(configuration).BuildServiceProvider();

        EmbeddingMismatchException failure = await Should.ThrowAsync<EmbeddingMismatchException>(
            () => services
                .GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()
                .GenerateAsync(["a question"], cancellationToken: Ct));

        failure.Message.ShouldContain(size == 768 ? "768" : "2 vectors");
    }

    [Fact]
    public async Task The_nearest_chunk_comes_first_and_its_score_is_a_distance()
    {
        await Ingestor.IngestAsync(TestCorpus.Of(("a", Sections(5))), Ct);
        ReadOnlyMemory<float> question = await _model.GenerateVectorAsync(
            "Title of a > Section 3\n\nText of section 3.",
            cancellationToken: Ct);

        List<VectorSearchResult<ChunkRecord>> found =
            await Chunks.SearchAsync(question, top: 5, cancellationToken: Ct).ToListAsync(Ct);

        found.Count.ShouldBe(5);
        found[0].Record.Text.ShouldBe("Text of section 3.");
        found[0].Score.ShouldNotBeNull().ShouldBe(0, tolerance: 0.0001);
        found.Select(result => result.Score!.Value).ShouldBeInOrder();
        found[1].Score.ShouldNotBeNull().ShouldBeGreaterThan(0.5);
    }

    [Fact]
    public async Task A_question_finds_a_passage_by_one_sentence_and_by_a_date_it_names()
    {
        const string question = "What is due on 31 January 2027?";
        GuidanceCorpus corpus = TestCorpus.Of(
            ("first", "Nothing here.\n"),
            ("sentence", $"Other matters. {question} More of them.\n"),
            ("date", "Pay by 31\nJanuary 2027. Or later.\n"),
            ("neither", "Pay by 31 October 2026.\n"));
        await Ingestor.IngestAsync(corpus, Ct);
        VectorStoreCollection<string, SentenceRecord> sentences =
            _scope.ServiceProvider.GetRequiredService<VectorStoreCollection<string, SentenceRecord>>();

        async Task<IEnumerable<string>> FindAsync(int nearest, int dated) =>
            (await new GuidanceRetriever(
                Chunks,
                sentences,
                CorpusChunks.Of(corpus),
                _model,
                Options.Create(new RetrievalOptions
                {
                    QueryPrefix = "",
                    MaxDistance = 2,
                    TopK = 1,
                    SentenceTopK = nearest,
                    DatedSentenceTopK = dated,
                }))
                .SearchAsync(question, Ct))
            .Select(chunk => chunk.DocumentId);

        string found = (await FindAsync(0, 0)).Single();
        (await FindAsync(1, 0)).ShouldBe(new[] { found, "sentence" }.Distinct());
        (await FindAsync(0, 5)).ShouldBe(new[] { found, "sentence", "date" }.Distinct(), ignoreOrder: true);
    }
}
