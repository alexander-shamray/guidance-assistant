using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Infrastructure.Persistence;
using GuidanceAssistant.IntegrationTests.Ingestion;
using GuidanceAssistant.UnitTests.Answering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace GuidanceAssistant.IntegrationTests.Asking;

public sealed class AskEndpointTests(SqlServerFixture sql) : IDisposable
{
    private const string Key = "a-key-for-tests";

    private const string Passage = "You must register if turnover goes over £90,000.";

    // Equal texts have equal vectors here, so a question in the words of the passage is the one that finds it.
    private const string CoveredQuestion = $"Title of vat/when > When\n\n{Passage}";

    private static readonly string Valid = Reply(new(
        true,
        "Once it goes over £90,000.",
        Confidence.High,
        [new ModelCitation("vat/when", Passage)]));

    private static readonly string Invented = Reply(new(
        true,
        "Once it goes over £85,000.",
        Confidence.High,
        [new ModelCitation("vat/when", "You must register if turnover goes over £85,000.")]));

    private readonly FakeEmbeddingGenerator _embeddings = new(1024);
    private readonly List<IDisposable> _hosts = [];
    private readonly string _database = sql.NewDatabase();

    private readonly GuidanceCorpus _corpus = TestCorpus.Of(("vat/when", $"## When\n\n{Passage}\n"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _hosts.ForEach(host => host.Dispose());
        _embeddings.Dispose();
    }

    private static string Reply(ModelAnswer answer) => JsonSerializer.Serialize(answer, AnswerJson.Options);

    private WebApplicationFactory<Program> Host(
        Action<IServiceCollection> models,
        Action<IWebHostBuilder>? settings = null,
        GuidanceCorpus? corpus = null)
    {
        WebApplicationFactory<Program> factory = new();
        _hosts.Add(factory);

        return factory.WithWebHostBuilder(web =>
        {
            web
                .UseSetting("Auth:ApiKeys:0:Name", "tests")
                .UseSetting("Auth:ApiKeys:0:Key", Key)
                .UseSetting("ConnectionStrings:Guidance", _database)
                .UseSetting("Retrieval:QueryPrefix", "")
                .ConfigureTestServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton(corpus ?? _corpus));
                    models(services);
                });
            settings?.Invoke(web);
        });
    }

    private WebApplicationFactory<Program> Host(params string[] replies) => Host(services => services
        .Replace(ServiceDescriptor.Singleton<IChatClient>(new ScriptedChatClient(replies)))
        .Replace(FakeEmbeddings()));

    private ServiceDescriptor FakeEmbeddings() =>
        ServiceDescriptor.Singleton<IEmbeddingGenerator<string, Embedding<float>>>(
            new SizedEmbeddingGenerator(_embeddings, 1024));

    private static async Task IngestAsync(WebApplicationFactory<Program> host, GuidanceCorpus corpus)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<Ingestor>().IngestAsync(corpus, Ct);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> AskAsync(
        WebApplicationFactory<Program> host,
        string? question,
        string? key = Key)
    {
        using HttpClient client = host.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Api-Key", key);

        using HttpResponseMessage response =
            await client.PostAsJsonAsync("/api/ask", new { question }, cancellationToken: Ct);

        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>(Ct));
    }

    [Fact]
    public async Task A_caller_without_a_key_is_unauthorised() =>
        (await AskAsync(Host(), CoveredQuestion, key: null)).Status.ShouldBe(HttpStatusCode.Unauthorized);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n ")]
    public async Task A_question_without_words_is_refused(string? question)
    {
        (HttpStatusCode status, JsonElement body) = await AskAsync(Host(), question);

        status.ShouldBe(HttpStatusCode.BadRequest);
        body.GetProperty("errors").EnumerateObject().Single().Name.ShouldBe("question", StringCompareShould.IgnoreCase);
    }

    [Fact]
    public async Task A_question_may_have_a_thousand_characters_and_no_more()
    {
        WebApplicationFactory<Program> host = Host();
        await IngestAsync(host, _corpus);

        (await AskAsync(host, new string('a', 1000))).Status.ShouldBe(HttpStatusCode.OK);
        (await AskAsync(host, new string('a', 1001))).Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_answer_carries_its_sources_and_what_produced_it()
    {
        WebApplicationFactory<Program> host = Host(Valid);
        await IngestAsync(host, _corpus);

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);

        status.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("status").GetString().ShouldBe("answered");
        body.GetProperty("answer").GetString().ShouldBe("Once it goes over £90,000.");
        body.GetProperty("confidence").GetString().ShouldBe("high");
        JsonElement citation = body.GetProperty("citations").EnumerateArray().ShouldHaveSingleItem();
        citation.GetProperty("documentId").GetString().ShouldBe("vat/when");
        citation.GetProperty("title").GetString().ShouldBe("Title of vat/when");
        citation.GetProperty("sourceUrl").GetString().ShouldBe("https://www.gov.uk/vat/when");
        citation.GetProperty("quote").GetString().ShouldBe(Passage);
        body.GetProperty("passages").GetArrayLength().ShouldBe(0);
        body.GetProperty("followUp").ValueKind.ShouldBe(JsonValueKind.Null);
        JsonElement meta = body.GetProperty("meta");
        meta.GetProperty("promptVersion").GetString().ShouldBe("answer.v1");
        meta.GetProperty("model").GetString().ShouldBe("scripted-model");
        meta.GetProperty("corpusVersion").GetString().ShouldBe(_corpus.Version);
        DateOnly.ParseExact(meta.GetProperty("asOf").GetString()!, "yyyy-MM-dd")
            .ShouldBeGreaterThanOrEqualTo(new DateOnly(2026, 12, 14));
    }

    [Fact]
    public async Task A_question_the_guidance_does_not_cover_gets_the_fixed_text()
    {
        WebApplicationFactory<Program> host = Host();
        await IngestAsync(host, _corpus);

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, "Who won the cup?");

        status.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("status").GetString().ShouldBe("notCovered");
        body.GetProperty("answer").GetString().ShouldBe("This is not covered by the guidance I have.");
        body.GetProperty("confidence").GetString().ShouldBe("none");
        body.GetProperty("citations").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Two_invalid_replies_are_a_bad_gateway_that_shows_neither()
    {
        WebApplicationFactory<Program> host = Host(Invented, Invented);
        await IngestAsync(host, _corpus);

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);

        status.ShouldBe(HttpStatusCode.BadGateway);
        body.GetProperty("code").GetString().ShouldBe("answer.invalid");
        body.GetRawText().ShouldNotContain("85,000");
    }

    [Theory]
    [InlineData("Models:Chat:Endpoint", null)]
    [InlineData("Models:Chat:Endpoint", 503)]
    [InlineData("Models:Embedding:Endpoint", null)]
    [InlineData("Models:Embedding:Endpoint", 503)]
    public async Task A_model_that_does_not_answer_is_service_unavailable(string setting, int? status)
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer model = LoopbackServer.Start();
        model.Given(Request.Create()).RespondWith(Response.Create().WithStatusCode(status ?? 200));
        string endpoint = $"{model.Url}/v1";
        if (status is null)
            model.Stop();

        WebApplicationFactory<Program> host = Host(
            services =>
            {
                if (setting.Contains("Chat"))
                    services.Replace(FakeEmbeddings());
            },
            web => web.UseSetting(setting, endpoint));

        (HttpStatusCode answered, JsonElement body) = await AskAsync(host, CoveredQuestion);

        answered.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
    }

    [Fact]
    public async Task An_embedding_of_another_size_is_service_unavailable_and_names_both_sizes()
    {
        await IngestAsync(Host(), _corpus);
        using FakeEmbeddingGenerator other = new(768);
        WebApplicationFactory<Program> host = Host(services => services
            .Replace(ServiceDescriptor.Singleton<IEmbeddingGenerator<string, Embedding<float>>>(
                new SizedEmbeddingGenerator(other, 1024))));

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
        body.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("768");
        body.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("1024");
    }

    [Fact]
    public async Task The_host_is_ready_only_with_the_corpus_it_was_ingested_from()
    {
        WebApplicationFactory<Program> host = Host();
        (await ReadyAsync(host)).ShouldContain("ingest");
        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);
        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("corpus.notReady");

        await IngestAsync(host, _corpus);
        (await ReadyAsync(host)).ShouldBe("ready");

        GuidanceCorpus newer = TestCorpus.Of(("vat/when", "## When\n\nOver £95,000.\n"));
        string problem = await ReadyAsync(Host(_ => { }, corpus: newer));
        problem.ShouldContain("ingest");
        problem.ShouldContain(CorpusChunks.Of(newer).Version);
        problem.ShouldContain(CorpusChunks.Of(_corpus).Version);
    }

    /// <summary>The probe's answer, with the description that goes to the log when it is not ready.</summary>
    private static async Task<string> ReadyAsync(WebApplicationFactory<Program> host)
    {
        using HttpClient client = host.CreateClient();
        using HttpResponseMessage probe = await client.GetAsync("/health/ready", Ct);
        HealthReport report = await host.Services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(check => check.Tags.Contains("ready"), Ct);

        probe.IsSuccessStatusCode.ShouldBe(report.Status == HealthStatus.Healthy);
        return probe.IsSuccessStatusCode
            ? "ready"
            : report.Entries.Single().Value.Description.ShouldNotBeNull();
    }
}
