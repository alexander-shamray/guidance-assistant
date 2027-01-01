using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Infrastructure.Models;
using GuidanceAssistant.Infrastructure.Persistence;
using GuidanceAssistant.IntegrationTests.Ingestion;
using GuidanceAssistant.UnitTests.Answering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace GuidanceAssistant.IntegrationTests.Asking;

public sealed class AskEndpointTests(SqlServerFixture sql) : IDisposable
{
    private const string Key = "a-key-for-tests";

    private const string Chat = "Chat";

    private const string Embedding = "Embedding";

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
        meta.GetProperty("promptVersion").GetString().ShouldBe("answer.v2");
        meta.GetProperty("model").GetString().ShouldBe("scripted-model");
        meta.GetProperty("corpusVersion").GetString().ShouldBe(_corpus.Version);
    }

    [Fact]
    public async Task An_answer_is_for_the_date_in_London()
    {
        await IngestAsync(Host(), _corpus);
        WebApplicationFactory<Program> host = Host(services => services
            .Replace(ServiceDescriptor.Singleton<IChatClient>(new ScriptedChatClient(Valid)))
            .Replace(FakeEmbeddings())
            .Replace(ServiceDescriptor.Singleton<TimeProvider>(
                new StoppedClock(new DateTimeOffset(2027, 4, 5, 23, 30, 0, TimeSpan.Zero)))));

        (HttpStatusCode _, JsonElement body) = await AskAsync(host, CoveredQuestion);

        body.GetProperty("meta").GetProperty("asOf").GetString().ShouldBe("2027-04-06");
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

    /// <summary>
    /// What is asked about while an ingest of another corpus runs: the database gives a passage of a document that
    /// this service does not have.
    /// </summary>
    [Fact]
    public async Task An_answer_from_a_document_the_corpus_does_not_hold_is_service_unavailable()
    {
        await IngestAsync(Host(), _corpus);
        GuidanceCorpus other = TestCorpus.Of(("vat/other", "## Other\n\nSomething else.\n"));
        WebApplicationFactory<Program> host = Host(services => services
            .Replace(ServiceDescriptor.Singleton<IChatClient>(new ScriptedChatClient(Valid)))
            .Replace(FakeEmbeddings())
            .Replace(ServiceDescriptor.Singleton(CorpusChunks.Of(_corpus)))
            .Replace(ServiceDescriptor.Singleton(other)));

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("corpus.notReady");
    }

    [Fact]
    public async Task Two_invalid_replies_are_a_bad_gateway_that_shows_neither()
    {
        using LogLines log = new();
        WebApplicationFactory<Program> host = Host(services => services
            .AddSingleton<ILoggerProvider>(log)
            .Replace(ServiceDescriptor.Singleton<IChatClient>(new ScriptedChatClient(Invented, "Not JSON, 85,000.")))
            .Replace(FakeEmbeddings()));
        await IngestAsync(host, _corpus);

        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);

        status.ShouldBe(HttpStatusCode.BadGateway);
        body.GetProperty("code").GetString().ShouldBe("answer.invalid");
        body.GetRawText().ShouldNotContain("85,000");
        string line = log.Lines.Where(text => text.Contains("not accepted")).ShouldHaveSingleItem();
        line.ShouldStartWith("Warning");
        line.ShouldContain("FailedCheck, then NotJson, 20 tokens");
        log.Lines.ShouldAllBe(text => !text.Contains("85,000") && !text.Contains(Passage));
    }

    /// <summary>A host whose chat or embedding model is the real client, over a server of the test's own.</summary>
    private WebApplicationFactory<Program> HostOver(
        string model,
        string endpoint,
        Action<IServiceCollection>? more = null) => Host(
            services =>
            {
                if (model == Chat)
                    services.Replace(FakeEmbeddings());

                more?.Invoke(services);
            },
            web => web.UseSetting($"Models:{model}:Endpoint", $"{endpoint}/v1"));

    [Theory]
    [InlineData(Chat)]
    [InlineData(Embedding)]
    public async Task A_model_that_refuses_the_connection_is_service_unavailable(string model)
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        string endpoint = server.Url!;
        server.Stop();

        (HttpStatusCode status, JsonElement body) = await AskAsync(HostOver(model, endpoint), CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
    }

    [Theory]
    [InlineData(Chat, 503, "", 2)]
    [InlineData(Chat, 401, "", 1)]
    [InlineData(Chat, 200, "", 1)]
    [InlineData(Chat, 200, "<html>a proxy's page</html>", 1)]
    [InlineData(Chat, 200, """{"id":"1","object":"chat.completion","choices":[""", 1)]
    [InlineData(Chat, 200, """{"error":{"message":"loading"}}""", 1)]
    [InlineData(Chat, 200, """{"id":"1","object":"chat.completion","created":1,"model":"m","choices":[]}""", 1)]
    [InlineData(Embedding, 503, "", 2)]
    [InlineData(Embedding, 200, "", 1)]
    [InlineData(Embedding, 200, "<html>a proxy's page</html>", 1)]
    [InlineData(Embedding, 200, """{"object":"list","data":[""", 1)]
    [InlineData(Embedding, 200, """{"error":{"message":"loading"}}""", 1)]
    public async Task A_model_whose_reply_cannot_be_used_is_service_unavailable(
        string model,
        int reply,
        string text,
        int requests)
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create()
            .WithStatusCode(reply)
            .WithHeader("Content-Type", "application/json")
            .WithBody(text));

        (HttpStatusCode status, JsonElement body) = await AskAsync(HostOver(model, server.Url!), CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
        server.LogEntries.Count.ShouldBe(requests);
    }

    /// <summary>
    /// Evaluation records what the engine asks for, above the client that is registered. A setting that the client
    /// adds or changes underneath would be in no recording's key, so there is none.
    /// </summary>
    [Fact]
    public async Task The_model_is_sent_what_the_engine_asks_for_and_no_other_setting()
    {
        using ScriptedChatClient asked = new(Valid);
        WebApplicationFactory<Program> host = Host(services => services
            .Replace(ServiceDescriptor.Singleton<IChatClient>(asked))
            .Replace(FakeEmbeddings()));
        await IngestAsync(host, _corpus);
        await AskAsync(host, CoveredQuestion);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create().WithStatusCode(400));

        await AskAsync(HostOver(Chat, server.Url!), CoveredQuestion);

        using JsonDocument sent = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body!);
        sent.RootElement.EnumerateObject().Select(property => property.Name).Order()
            .ShouldBe(["max_completion_tokens", "messages", "model", "response_format", "temperature"]);
        sent.RootElement.GetProperty("model").GetString().ShouldBe("qwen4-35b");
        sent.RootElement.GetProperty("temperature").GetDouble().ShouldBe(0);
        sent.RootElement.GetProperty("max_completion_tokens").GetInt32().ShouldBe(1200);
        sent.RootElement.GetProperty("messages").EnumerateArray()
            .Select(message => (message.GetProperty("role").GetString(), message.GetProperty("content").GetString()))
            .ShouldBe(asked.Requests.Single().Select(message => ((string?)message.Role.Value, (string?)message.Text)));
    }

    [Fact]
    public async Task The_embedding_model_is_sent_the_text_and_no_other_setting()
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create().WithStatusCode(400));

        await AskAsync(HostOver(Embedding, server.Url!), CoveredQuestion);

        using JsonDocument sent = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body!);
        sent.RootElement.GetProperty("input").ToString().ShouldContain("You must register");
        sent.RootElement.EnumerateObject().Select(property => property.Name).Order()
            .ShouldBe(["dimensions", "encoding_format", "input", "model"]);
    }

    [Fact]
    public async Task A_request_the_model_calls_bad_is_a_fault_of_this_service()
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create().WithStatusCode(400).WithBody("secret detail"));

        (HttpStatusCode status, JsonElement body) = await AskAsync(HostOver(Chat, server.Url!), CoveredQuestion);

        status.ShouldBe(HttpStatusCode.InternalServerError);
        body.GetRawText().ShouldNotContain("secret detail");
    }

    /// <summary>The codes of OpenAI and of llama.cpp for a prompt that the model's context cannot hold.</summary>
    [Theory]
    [InlineData("""{"error":{"message":"secret detail","type":"invalid","code":"context_length_exceeded"}}""")]
    [InlineData("""{"error":{"code":400,"message":"secret detail","type":"exceed_context_size_error","n_ctx":8192}}""")]
    public async Task A_prompt_longer_than_the_model_reads_is_service_unavailable_and_says_so(string refusal)
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create()
            .WithStatusCode(400)
            .WithHeader("Content-Type", "application/json")
            .WithBody(refusal));

        (HttpStatusCode status, JsonElement body) = await AskAsync(HostOver(Chat, server.Url!), CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
        body.GetProperty("detail").GetString().ShouldNotBeNull().ShouldContain("shorter question");
        body.GetRawText().ShouldNotContain("secret detail");
    }

    [Fact]
    public async Task A_model_that_hangs_is_a_gateway_timeout()
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();
        server.Given(Request.Create()).RespondWith(Response.Create().WithDelay(TimeSpan.FromSeconds(20)));

        (HttpStatusCode status, JsonElement body) =
            await AskAsync(HostOver(Chat, server.Url!, ShortTimeout), CoveredQuestion);

        status.ShouldBe(HttpStatusCode.GatewayTimeout);
        body.GetProperty("code").GetString().ShouldBe("request.timed_out");
    }

    [Theory]
    [InlineData(Chat)]
    [InlineData(Embedding)]
    public async Task A_model_that_drops_the_connection_and_then_hangs_is_a_gateway_timeout(string model)
    {
        await IngestAsync(Host(), _corpus);
        using DroppingServer server = new();

        (HttpStatusCode status, JsonElement body) =
            await AskAsync(HostOver(model, server.Url, ShortTimeout), CoveredQuestion);

        server.Connections.ShouldBe(2);
        status.ShouldBe(HttpStatusCode.GatewayTimeout);
        body.GetProperty("code").GetString().ShouldBe("request.timed_out");
    }

    [Theory]
    [InlineData(Chat)]
    [InlineData(Embedding)]
    public async Task A_model_that_takes_longer_than_its_own_limit_is_service_unavailable(string model)
    {
        await IngestAsync(Host(), _corpus);
        using WireMockServer server = LoopbackServer.Start();

        // Beyond the minute of the request, which would else be what ends it.
        server.Given(Request.Create()).RespondWith(Response.Create().WithDelay(TimeSpan.FromSeconds(90)));

        (HttpStatusCode status, JsonElement body) = await AskAsync(
            HostOver(model, server.Url!, services => services
                .PostConfigure<ChatModelOptions>(options => options.TimeoutSeconds = 1)
                .PostConfigure<EmbeddingModelOptions>(options => options.TimeoutSeconds = 1)),
            CoveredQuestion);

        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("model.unavailable");
    }

    // Longer than the client waits before its one retry, which is under two seconds.
    private static void ShortTimeout(IServiceCollection services) => services
        .PostConfigure<RequestTimeoutOptions>(options => options.DefaultPolicy = new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromSeconds(4),
            TimeoutStatusCode = options.DefaultPolicy!.TimeoutStatusCode,
            WriteTimeoutResponse = options.DefaultPolicy.WriteTimeoutResponse,
        });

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
        ManualClock clock = new();
        WebApplicationFactory<Program> host = Host(services => services
            .Replace(FakeEmbeddings())
            .Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        (await ReadyAsync(host)).ShouldContain("ingest");
        (HttpStatusCode status, JsonElement body) = await AskAsync(host, CoveredQuestion);
        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().ShouldBe("corpus.notReady");

        await IngestAsync(host, _corpus);
        clock.Advance(TimeSpan.FromSeconds(5));
        (await ReadyAsync(host)).ShouldBe("ready");

        GuidanceCorpus newer = TestCorpus.Of(("vat/when", "## When\n\nOver £95,000.\n"));
        string problem = await ReadyAsync(Host(_ => { }, corpus: newer));
        problem.ShouldContain("ingest");
        problem.ShouldContain(CorpusChunks.Of(newer).Version);
        problem.ShouldContain(CorpusChunks.Of(_corpus).Version);
    }

    [Fact]
    public async Task Probes_within_five_seconds_make_one_query_between_them()
    {
        await IngestAsync(Host(), _corpus);
        ManualClock clock = new();
        QueryCounter queries = new();
        WebApplicationFactory<Program> host = Host(services => services
            .ConfigureDbContext<GuidanceDbContext>(options => options.AddInterceptors(queries))
            .Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using HttpClient client = host.CreateClient();

        HttpStatusCode[] statuses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ProbeAsync()));
        statuses.ShouldAllBe(status => status == HttpStatusCode.OK);
        queries.Count.ShouldBe(1);

        clock.Advance(TimeSpan.FromSeconds(5) - TimeSpan.FromTicks(1));
        (await ProbeAsync()).ShouldBe(HttpStatusCode.OK);
        queries.Count.ShouldBe(1);

        clock.Advance(TimeSpan.FromTicks(1));
        (await ProbeAsync()).ShouldBe(HttpStatusCode.OK);
        queries.Count.ShouldBe(2);

        async Task<HttpStatusCode> ProbeAsync()
        {
            using HttpResponseMessage probe = await client.GetAsync("/health/ready", Ct);
            return probe.StatusCode;
        }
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
