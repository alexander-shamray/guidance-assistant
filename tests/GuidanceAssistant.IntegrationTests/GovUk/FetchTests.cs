using System.Text.Json;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Infrastructure.GovUk;
using GuidanceAssistant.Ingestion;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace GuidanceAssistant.IntegrationTests.GovUk;

public sealed class FetchTests : IDisposable
{
    private readonly WireMockServer _govUk = LoopbackServer.Start();
    private readonly HttpClient _http;
    private readonly GovUkClient _client;
    private readonly TemporaryDirectory _directory = new();

    public FetchTests()
    {
        _http = GovUkClient.CreateHttp(new Uri(_govUk.Url!));
        _client = new GovUkClient(_http, new FixedClock(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero)));
    }

    public void Dispose()
    {
        _http.Dispose();
        _govUk.Dispose();
        _directory.Dispose();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string CorpusVersion(string directory) => GuidanceCorpus.Load(directory).Version;

    private void Publish(string path, object page) =>
        _govUk
            .Given(Request.Create().WithPath($"/api/content/{path}").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(JsonSerializer.Serialize(page)));

    private void PublishGuide(string path, string body = "<p>You must register.</p>") =>
        Publish(path, new
        {
            base_path = $"/{path}",
            document_type = "guide",
            title = "Register for VAT ",
            public_updated_at = "2024-10-10T17:19:32+01:00",
            withdrawn_notice = new { },
            details = new
            {
                parts = new[]
                {
                    new { slug = "when", title = "When to register", body },
                    new { slug = "how", title = "How to register ", body = "<p>Online.</p>" },
                },
            },
        });

    private static object Section(string path, string title) => new
    {
        base_path = $"/{path}",
        document_type = "manual_section",
        title,
        public_updated_at = "2026-10-16T14:18:36+01:00",
        details = new { body = $"<h2>{title}</h2><p>Text.</p>" },
    };

    private string Sources(params string[] paths)
    {
        string file = Path.Combine(_directory.Path, "sources.json");
        File.WriteAllText(file, JsonSerializer.Serialize(paths));
        return file;
    }

    [Fact]
    public async Task A_guide_gives_one_document_per_part()
    {
        PublishGuide("register-for-vat");

        IReadOnlyList<CorpusDocument> documents = await _client.FetchAsync(["register-for-vat"], Ct);

        documents.Select(d => d.Entry.Id).ShouldBe(["register-for-vat/when", "register-for-vat/how"]);
        documents[0].Markdown.ShouldBe("You must register.\n");
        documents[0].Entry.ShouldBe(new ManifestEntry(
            "register-for-vat/when",
            "Register for VAT: When to register",
            new Uri("https://www.gov.uk/register-for-vat/when"),
            UpdatedOn: new DateOnly(2024, 10, 10),
            RetrievedOn: new DateOnly(2026, 12, 14),
            Licence: "OGL-UK-3.0",
            ContentHash: GuidanceCorpus.HashOf("You must register.\n")));
        documents[1].Entry.Title.ShouldBe("Register for VAT: How to register");
    }

    [Fact]
    public async Task A_manual_gives_one_document_per_section()
    {
        Publish("guidance/mtd", new
        {
            base_path = "/guidance/mtd",
            document_type = "manual",
            title = "Use MTD",
            public_updated_at = "2026-11-18T12:24:29+00:00",
            details = new
            {
                body = "",
                child_section_groups = new[]
                {
                    new
                    {
                        title = "Contents",
                        child_sections = new[]
                        {
                            new { base_path = "/guidance/mtd/software", title = "Get your software ready  " },
                            new { base_path = "/guidance/mtd/records", title = "Create digital records" },
                        },
                    },
                },
            },
        });
        Publish("guidance/mtd/software", Section("guidance/mtd/software", "Get your software ready  "));
        Publish("guidance/mtd/records", Section("guidance/mtd/records", "Create digital records"));

        IReadOnlyList<CorpusDocument> documents = await _client.FetchAsync(["guidance/mtd"], Ct);

        documents.Select(d => d.Entry.Id).ShouldBe(["guidance/mtd/software", "guidance/mtd/records"]);
        documents[0].Entry.Title.ShouldBe("Use MTD: Get your software ready");
        documents[0].Entry.UpdatedOn.ShouldBe(new DateOnly(2026, 10, 16));
        documents[1].Markdown.ShouldBe("## Create digital records\n\nText.\n");
    }

    [Theory]
    [InlineData(301)]
    [InlineData(303)]
    [InlineData(404)]
    [InlineData(503)]
    public async Task A_redirect_or_404_fails_and_names_the_path(int status)
    {
        PublishGuide("new-home");
        _govUk
            .Given(Request.Create().WithPath("/api/content/moved").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Location", "/api/content/new-home"));

        HttpRequestException failure =
            await Should.ThrowAsync<HttpRequestException>(() => _client.FetchAsync(["moved"], Ct));

        failure.Message.ShouldContain("'moved'");
        failure.Message.ShouldContain($"{status}");
    }

    [Fact]
    public async Task A_withdrawn_page_is_refused()
    {
        Publish("old", new
        {
            base_path = "/old",
            document_type = "guide",
            title = "Old",
            public_updated_at = "2014-10-10T17:19:32+01:00",
            withdrawn_notice = new { withdrawn_at = "2020-01-01T00:00:00Z" },
            details = new { parts = new[] { new { slug = "a", title = "A", body = "<p>Old.</p>" } } },
        });

        (await Should.ThrowAsync<InvalidDataException>(() => _client.FetchAsync(["old"], Ct)))
            .Message.ShouldContain("'old'");
    }

    [Fact]
    public async Task A_page_of_another_kind_is_refused()
    {
        Publish("calculate", new
        {
            base_path = "/calculate",
            document_type = "transaction",
            title = "Calculate",
            public_updated_at = "2014-10-10T17:19:32+01:00",
            details = new { },
        });

        (await Should.ThrowAsync<InvalidDataException>(() => _client.FetchAsync(["calculate"], Ct)))
            .Message.ShouldContain("'calculate'");
    }

    [Fact]
    public async Task A_page_with_no_text_is_refused()
    {
        PublishGuide("register-for-vat", body: "<p> </p>");

        (await Should.ThrowAsync<InvalidDataException>(() => _client.FetchAsync(["register-for-vat"], Ct)))
            .Message.ShouldContain("'register-for-vat/when'");
    }

    [Fact]
    public async Task The_command_writes_a_corpus_that_loads()
    {
        PublishGuide("register-for-vat");
        string corpus = Path.Combine(_directory.Path, "corpus");

        await FetchCommand.RunAsync(_client, Sources("register-for-vat"), corpus, Ct);

        GuidanceCorpus.Load(corpus).Documents.Count.ShouldBe(2);
        File.ReadAllText(Path.Combine(corpus, GuidanceCorpus.ManifestFile)).ShouldNotContain('\r');
    }

    [Fact]
    public async Task A_document_no_longer_fetched_leaves_the_corpus()
    {
        PublishGuide("register-for-vat");
        PublishGuide("corporation-tax");
        string corpus = Path.Combine(_directory.Path, "corpus");
        await FetchCommand.RunAsync(_client, Sources("register-for-vat", "corporation-tax"), corpus, Ct);

        await FetchCommand.RunAsync(_client, Sources("corporation-tax"), corpus, Ct);

        GuidanceCorpus
            .Load(corpus)
            .Documents.Select(d => d.Entry.Id)
            .ShouldBe(["corporation-tax/how", "corporation-tax/when"]);
    }

    [Fact]
    public async Task A_failed_fetch_leaves_the_corpus_directory_as_it_was()
    {
        PublishGuide("register-for-vat");
        string corpus = Path.Combine(_directory.Path, "corpus");
        await FetchCommand.RunAsync(_client, Sources("register-for-vat"), corpus, Ct);
        string before = CorpusVersion(corpus);
        _govUk.Reset();
        PublishGuide("register-for-vat", body: "<p>Changed.</p>");

        await Should.ThrowAsync<HttpRequestException>(
            () => FetchCommand.RunAsync(_client, Sources("register-for-vat", "missing"), corpus, Ct));

        CorpusVersion(corpus).ShouldBe(before);
    }

    [Fact]
    public async Task A_list_of_no_or_repeated_pages_leaves_the_corpus_directory_as_it_was()
    {
        PublishGuide("register-for-vat");
        string corpus = Path.Combine(_directory.Path, "corpus");
        await FetchCommand.RunAsync(_client, Sources("register-for-vat"), corpus, Ct);
        string before = CorpusVersion(corpus);

        await Should.ThrowAsync<InvalidDataException>(() => FetchCommand.RunAsync(_client, Sources(), corpus, Ct));
        await Should.ThrowAsync<InvalidDataException>(
            () => FetchCommand.RunAsync(_client, Sources("register-for-vat", "register-for-vat"), corpus, Ct));

        CorpusVersion(corpus).ShouldBe(before);
    }

    [Fact]
    public async Task Writing_that_stops_half_way_leaves_the_corpus_directory_as_it_was()
    {
        PublishGuide("register-for-vat");
        string corpus = Path.Combine(_directory.Path, "corpus");
        await FetchCommand.RunAsync(_client, Sources("register-for-vat"), corpus, Ct);
        string before = CorpusVersion(corpus);
        GuidanceCorpus changed = GuidanceCorpus.Of(
            GuidanceCorpus.Load(corpus).Documents.Select(d => d with { Markdown = "Changed.\n" }));

        await Should.ThrowAsync<OperationCanceledException>(
            () => CorpusWriter.WriteAsync(corpus, changed, new CancellationToken(canceled: true)));

        CorpusVersion(corpus).ShouldBe(before);
    }

    [Fact]
    public async Task A_directory_in_use_is_left_as_it_was()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to move a file that is open.");
        PublishGuide("register-for-vat");
        string corpus = Path.Combine(_directory.Path, "corpus");
        await FetchCommand.RunAsync(_client, Sources("register-for-vat"), corpus, Ct);
        string before = CorpusVersion(corpus);
        GuidanceCorpus changed = GuidanceCorpus.Of(
            GuidanceCorpus.Load(corpus).Documents.Select(d => d with { Markdown = "Changed.\n" }));

        await using (File.Open(Directory.EnumerateFiles(corpus).Max()!, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Should.ThrowAsync<IOException>(() => CorpusWriter.WriteAsync(corpus, changed, Ct));

        CorpusVersion(corpus).ShouldBe(before);
        Directory.EnumerateDirectories(_directory.Path).ShouldBe([corpus]);
    }

    [Fact]
    public async Task Requests_say_which_client_they_come_from()
    {
        PublishGuide("register-for-vat");

        await _client.FetchAsync(["register-for-vat"], Ct);

        _govUk.LogEntries.Single().RequestMessage!.Headers!["User-Agent"].ShouldBe(["guidance-assistant"]);
    }
}
