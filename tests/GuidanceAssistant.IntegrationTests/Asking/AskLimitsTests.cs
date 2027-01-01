using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Asking;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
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
using Microsoft.Extensions.Logging;

namespace GuidanceAssistant.IntegrationTests.Asking;

/// <summary>What one caller, and all of them together, may spend, and what is kept of who spent it.</summary>
public sealed class AskLimitsTests(SqlServerFixture sql) : IDisposable
{
    private const string Key = "a-key-for-tests";

    private const string SecondKey = "a-second-key-for-tests";

    private const string OtherKey = "another-key-for-tests";

    private const string ThirdKey = "a-third-caller-for-tests";

    private const string Passage = "You must register if turnover goes over £90,000.";

    private const string Question = $"Title of vat/when > When\n\n{Passage}";

    private static readonly string Valid = Reply(Passage);

    private static readonly string Invented = Reply("You must register if turnover goes over £85,000.");

    private readonly FakeEmbeddingGenerator _embeddings = new(1024);
    private readonly WebApplicationFactory<Program> _factory = new();
    private readonly string _database = sql.NewDatabase();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _factory.Dispose();
        _embeddings.Dispose();
    }

    private static string Reply(string quote) => JsonSerializer.Serialize(
        new ModelAnswer(true, "Once it goes over.", Confidence.High, [new ModelCitation("vat/when", quote)]),
        AnswerJson.Options);

    /// <summary>A host that knows "tests" by two keys, and "others" and "third" by one each.</summary>
    private WebApplicationFactory<Program> Host(
        IChatClient chat,
        ILoggerProvider? log = null,
        params (string Name, string Value)[] limits) => _factory.WithWebHostBuilder(web =>
    {
        web
            .UseSetting("Auth:ApiKeys:0:Name", "tests")
            .UseSetting("Auth:ApiKeys:0:Key", Key)
            .UseSetting("Auth:ApiKeys:1:Name", "tests")
            .UseSetting("Auth:ApiKeys:1:Key", SecondKey)
            .UseSetting("Auth:ApiKeys:2:Name", "others")
            .UseSetting("Auth:ApiKeys:2:Key", OtherKey)
            .UseSetting("Auth:ApiKeys:3:Name", "third")
            .UseSetting("Auth:ApiKeys:3:Key", ThirdKey)
            .UseSetting("ConnectionStrings:Guidance", _database)
            .UseSetting("Retrieval:QueryPrefix", "")
            .ConfigureTestServices(services =>
            {
                services
                    .Replace(ServiceDescriptor.Singleton(TestCorpus.Of(("vat/when", $"## When\n\n{Passage}\n"))))
                    .Replace(ServiceDescriptor.Singleton(chat))
                    .Replace(ServiceDescriptor.Singleton<IEmbeddingGenerator<string, Embedding<float>>>(_embeddings));
                if (log is not null)
                    services.AddSingleton(log);
            });
        foreach ((string name, string value) in limits)
            web.UseSetting(name, value);
    });

    private static async Task IngestAsync(WebApplicationFactory<Program> host)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IServiceProvider services = scope.ServiceProvider;
        await services.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(Ct);
        await services.GetRequiredService<Ingestor>().IngestAsync(services.GetRequiredService<GuidanceCorpus>(), Ct);
    }

    private static async Task<Asked> AskAsync(
        WebApplicationFactory<Program> host,
        string key,
        HttpContent? content = null)
    {
        using HttpClient client = host.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/ask")
        {
            Content = content ?? JsonContent.Create(new { question = Question }),
        };
        request.Headers.Add("X-Api-Key", key);

        using HttpResponseMessage response = await client.SendAsync(request, Ct);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return new Asked(
            response.StatusCode,
            body.TryGetProperty("code", out JsonElement code) ? code.GetString() : null,
            response.Headers.RetryAfter?.Delta?.TotalSeconds);
    }

    [Fact]
    public async Task A_caller_over_its_limit_is_refused_whichever_key_it_sends_and_another_is_served()
    {
        using ScriptedChatClient chat = new(Valid, Valid, Valid);
        WebApplicationFactory<Program> host = Host(chat, limits: ("Limits:RequestsPerMinute", "2"));
        await IngestAsync(host);
        (await AskAsync(host, Key)).Status.ShouldBe(HttpStatusCode.OK);
        (await AskAsync(host, SecondKey)).Status.ShouldBe(HttpStatusCode.OK);

        foreach (string key in new[] { Key, SecondKey })
        {
            Asked refused = await AskAsync(host, key);

            refused.Status.ShouldBe(HttpStatusCode.TooManyRequests);
            refused.Code.ShouldBe("caller.overLimit");
            refused.RetryAfter.ShouldNotBeNull().ShouldBeInRange(1, 60);
        }

        (await AskAsync(host, OtherKey)).Status.ShouldBe(HttpStatusCode.OK);
        chat.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task One_caller_leaves_a_place_for_another_and_no_more_are_served_at_once_than_the_limit()
    {
        using HeldChatClient chat = new(Valid);
        WebApplicationFactory<Program> host = Host(
            chat,
            limits: [("Limits:MaxConcurrent", "2"), ("Limits:RequestsPerMinute", "2")]);
        await IngestAsync(host);
        Task<Asked> first = AskAsync(host, Key);
        bool firstRefused = await IsRefusedAsync(first);
        Task<Asked> sameCaller = AskAsync(host, SecondKey);
        bool sameCallerRefused = await IsRefusedAsync(sameCaller);
        Task<Asked> second = AskAsync(host, OtherKey);
        bool secondRefused = await IsRefusedAsync(second);
        Task<Asked> third = AskAsync(host, ThirdKey);
        bool thirdRefused = await IsRefusedAsync(third);
        using HttpClient client = host.CreateClient();
        using HttpResponseMessage probe = await client.GetAsync("/health/ready", Ct);
        chat.Release();

        firstRefused.ShouldBeFalse();
        sameCallerRefused.ShouldBeTrue("one caller took both places");
        secondRefused.ShouldBeFalse();
        thirdRefused.ShouldBeTrue("a third question was let in");
        (await sameCaller).ShouldBe(new Asked(HttpStatusCode.TooManyRequests, "service.busy", 5));
        (await third).ShouldBe(new Asked(HttpStatusCode.TooManyRequests, "service.busy", 5));
        probe.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await first).Status.ShouldBe(HttpStatusCode.OK);
        (await second).Status.ShouldBe(HttpStatusCode.OK);

        // The second of its two in a minute, so the refusal between them was not counted.
        (await AskAsync(host, Key)).Status.ShouldBe(HttpStatusCode.OK);

        // A question that is let in waits for the model, which answers nobody yet.
        async Task<bool> IsRefusedAsync(Task<Asked> asked)
        {
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            Task reached = chat.AskedAsync(stop.Token);
            bool refused = await Task.WhenAny(asked, reached) == asked;
            await stop.CancelAsync();
            return refused;
        }
    }

    [Fact]
    public async Task The_only_place_there_is_goes_to_whoever_asks()
    {
        using ScriptedChatClient chat = new(Valid);
        WebApplicationFactory<Program> host = Host(chat, limits: ("Limits:MaxConcurrent", "1"));
        await IngestAsync(host);

        (await AskAsync(host, Key)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(8192, false, HttpStatusCode.OK)]
    [InlineData(8193, false, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData(8192, true, HttpStatusCode.OK)]
    [InlineData(8193, true, HttpStatusCode.RequestEntityTooLarge)]
    public async Task A_body_has_room_for_the_longest_question_escaped_and_little_more(
        int size,
        bool chunked,
        HttpStatusCode expected)
    {
        using ScriptedChatClient chat = new();
        WebApplicationFactory<Program> host = Host(chat);

        // The limit is the server's to hold, and the one in memory holds none.
        host.UseKestrel(0);
        host.StartServer();
        await IngestAsync(host);
        host.ClientOptions.BaseAddress.IsLoopback.ShouldBeTrue();
        string escaped = string.Concat(Enumerable.Repeat(@"\u0061", AskQueryValidator.LongestQuestion));
        string json = $$"""{"question":"{{escaped}}"}""".PadRight(size);
        using HttpContent content = chunked
            ? new UnsizedContent(json)
            : new StringContent(json, Encoding.UTF8, "application/json");

        (await AskAsync(host, Key, content)).Status.ShouldBe(expected);
    }

    [Fact]
    public async Task What_each_reply_spent_is_logged_under_the_name_of_its_caller()
    {
        using LogLines log = new();
        using ScriptedChatClient chat = new(Valid, Invented, Valid);
        WebApplicationFactory<Program> host = Host(chat, log);
        await IngestAsync(host);

        (await AskAsync(host, Key)).Status.ShouldBe(HttpStatusCode.OK);
        (await AskAsync(host, OtherKey)).Status.ShouldBe(HttpStatusCode.OK);

        string[] spent = [.. log.Lines.Where(line => line.Contains("100 tokens in and 10 out"))];
        spent.Length.ShouldBe(3);
        spent.ShouldAllBe(line => line.StartsWith("Information") && line.Contains("scripted-model"));
        spent[0].ShouldContain("[Caller=tests]");
        spent[1].ShouldContain("[Caller=others]");
        spent[2].ShouldContain("[Caller=others]");
    }

    [Theory]
    [InlineData("Limits:RequestsPerMinute")]
    [InlineData("Limits:MaxConcurrent")]
    public void A_limit_of_none_stops_the_start(string setting)
    {
        using ScriptedChatClient chat = new();

        Should
            .Throw<Exception>(() => Host(chat, limits: (setting, "0")).CreateClient())
            .ToString().ShouldContain(setting.Split(':')[^1]);
    }

    /// <param name="Code">Of a refusal, and null for an answer.</param>
    /// <param name="RetryAfter">In seconds.</param>
    private sealed record Asked(HttpStatusCode Status, string? Code, double? RetryAfter);

    /// <summary>JSON whose length is not told ahead, so that it is sent in chunks.</summary>
    private sealed class UnsizedContent : HttpContent
    {
        private readonly byte[] _json;

        public UnsizedContent(string json)
        {
            _json = Encoding.UTF8.GetBytes(json);
            Headers.ContentType = new("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(_json).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
