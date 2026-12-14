using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Infrastructure;
using GuidanceAssistant.Infrastructure.GovUk;
using GuidanceAssistant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.IntegrationTests.Ingestion;

public sealed class IngestorTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Dimensions = 1024;

    private readonly FakeEmbeddingGenerator _model = new(Dimensions);
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Ingestor Ingestor => _scope.ServiceProvider.GetRequiredService<Ingestor>();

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

    private static async Task<GuidanceCorpus> CorpusAsync(params (string Id, string Markdown)[] documents)
    {
        using TemporaryDirectory directory = new();
        List<CorpusDocument> written =
        [
            .. documents.Select(d => new CorpusDocument(
                new ManifestEntry(
                    d.Id,
                    $"Title of {d.Id}",
                    new Uri($"https://www.gov.uk/{d.Id}"),
                    UpdatedOn: new DateOnly(2026, 4, 6),
                    RetrievedOn: new DateOnly(2026, 12, 14),
                    Licence: "OGL-UK-3.0",
                    ContentHash: GuidanceCorpus.HashOf(d.Markdown)),
                d.Markdown)),
        ];
        await CorpusWriter.WriteAsync(directory.Path, written, Ct);
        return GuidanceCorpus.Load(directory.Path);
    }

    private static string Sections(int count) =>
        string.Concat(Enumerable.Range(1, count).Select(n => $"## Section {n}\n\nText of section {n}.\n\n"));

    private async Task<List<ChunkRecord>> StoredAsync() =>
        await Chunks.GetAsync(record => record.DocumentId != "", top: 1000, cancellationToken: Ct).ToListAsync(Ct);

    [Fact]
    public async Task A_chunk_is_embedded_with_its_headings_and_stored_with_its_text()
    {
        await Ingestor.IngestAsync(await CorpusAsync(("vat", "## When\n\nAt £90,000.\n")), Ct);

        _model.Texts.ShouldBe(["Title of vat > When\n\nAt £90,000."]);
        ChunkRecord stored = (await StoredAsync()).Single();
        stored.DocumentId.ShouldBe("vat");
        stored.HeadingPath.ShouldBe("Title of vat > When");
        stored.Text.ShouldBe("At £90,000.");
        Chunks.Name.ShouldBe("chunks_fake_embedding_0_6b");
    }

    [Fact]
    public async Task A_second_ingest_embeds_nothing()
    {
        GuidanceCorpus corpus = await CorpusAsync(("a", Sections(40)), ("b", Sections(3)));

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 43, Unchanged: 0, Deleted: 0));
        int calls = _model.Calls;

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 0, Unchanged: 43, Deleted: 0));
        _model.Calls.ShouldBe(calls);
    }

    [Fact]
    public async Task A_changed_section_embeds_only_its_own_chunks_and_deletes_the_old_ones()
    {
        await Ingestor.IngestAsync(await CorpusAsync(("a", "## One\n\nFirst.\n\n## Two\n\nSecond.\n")), Ct);
        _model.Texts.Clear();

        IngestReport report = await Ingestor.IngestAsync(
            await CorpusAsync(("a", "## One\n\nFirst.\n\n## Two\n\nSecond, changed.\n")),
            Ct);

        report.ShouldBe(new IngestReport(Embedded: 1, Unchanged: 1, Deleted: 1));
        _model.Texts.ShouldBe(["Title of a > Two\n\nSecond, changed."]);
        (await StoredAsync()).Select(record => record.Text).ShouldBe(["First.", "Second, changed."], ignoreOrder: true);
    }

    [Fact]
    public async Task A_run_stopped_half_way_is_not_ready_and_the_next_run_embeds_only_the_rest()
    {
        GuidanceCorpus corpus = await CorpusAsync(("a", Sections(40)));
        _model.FailingCall = 2;

        await Should.ThrowAsync<HttpRequestException>(() => Ingestor.IngestAsync(corpus, Ct));

        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();

        (await Ingestor.IngestAsync(corpus, Ct)).ShouldBe(new IngestReport(Embedded: 8, Unchanged: 32, Deleted: 0));
        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBe(corpus.Version);
    }

    [Fact]
    public async Task A_run_that_fails_after_a_complete_one_is_not_ready()
    {
        await Ingestor.IngestAsync(await CorpusAsync(("a", Sections(1))), Ct);
        _model.FailingCall = _model.Calls + 1;

        await Should.ThrowAsync<HttpRequestException>(
            async () => await Ingestor.IngestAsync(await CorpusAsync(("a", Sections(2))), Ct));

        (await Log.ReadyVersionAsync(Chunks.Name, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Another_collection_is_not_ready()
    {
        await Ingestor.IngestAsync(await CorpusAsync(("a", Sections(1))), Ct);

        (await Log.ReadyVersionAsync("chunks_another_model", Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_vector_of_another_size_stops_the_ingest()
    {
        using FakeEmbeddingGenerator other = new(768);
        await using ServiceProvider services = Services(other);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(Ct);
        GuidanceCorpus corpus = await CorpusAsync(("a", Sections(1)));

        EmbeddingSizeException failure = await Should.ThrowAsync<EmbeddingSizeException>(
            () => scope.ServiceProvider.GetRequiredService<Ingestor>().IngestAsync(corpus, Ct));

        failure.Message.ShouldContain("768");
        failure.Message.ShouldContain("1024");
    }

    [Fact]
    public async Task The_nearest_chunk_comes_first_and_its_score_is_a_distance()
    {
        await Ingestor.IngestAsync(await CorpusAsync(("a", Sections(5))), Ct);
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
}
