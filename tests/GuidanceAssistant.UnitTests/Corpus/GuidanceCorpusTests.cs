using System.Text.Json;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.UnitTests.Corpus;

public sealed class GuidanceCorpusTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    private static ManifestEntry Entry(string id, string markdown) => new(
        id,
        $"Title of {id}",
        new Uri($"https://www.gov.uk/{id}"),
        UpdatedOn: new DateOnly(2026, 4, 6),
        RetrievedOn: new DateOnly(2026, 12, 14),
        Licence: "OGL-UK-3.0",
        ContentHash: GuidanceCorpus.HashOf(markdown));

    private void WriteDocument(string id, string markdown) =>
        File.WriteAllText(Path.Combine(_directory.Path, GuidanceCorpus.FileNameOf(id)), markdown);

    private void WriteManifest(params ManifestEntry[] entries) =>
        File.WriteAllText(
            Path.Combine(_directory.Path, GuidanceCorpus.ManifestFile),
            JsonSerializer.Serialize(entries, GuidanceCorpus.ManifestJson));

    private GuidanceCorpus Load(params (string Id, string Markdown)[] documents)
    {
        foreach ((string id, string markdown) in documents)
            WriteDocument(id, markdown);

        WriteManifest([.. documents.Select(d => Entry(d.Id, d.Markdown))]);
        return GuidanceCorpus.Load(_directory.Path);
    }

    [Fact]
    public void A_document_is_loaded_with_its_text_and_its_source()
    {
        GuidanceCorpus corpus = Load(("vat/register", "You must register.\n"));

        CorpusDocument document = corpus.Find("vat/register").ShouldNotBeNull();
        document.Markdown.ShouldBe("You must register.\n");
        document.Entry.SourceUrl.ShouldBe(new Uri("https://www.gov.uk/vat/register"));
        document.Entry.UpdatedOn.ShouldBe(new DateOnly(2026, 4, 6));
        corpus.Find("vat").ShouldBeNull();
    }

    [Fact]
    public void Version_is_the_same_whatever_order_the_manifest_lists()
    {
        string first = Load(("a", "one\n"), ("b", "two\n")).Version;
        string second = Load(("b", "two\n"), ("a", "one\n")).Version;

        second.ShouldBe(first);
        first.ShouldMatch("^[0-9a-f]{12}$");
    }

    [Fact]
    public void Version_changes_when_one_document_changes()
    {
        string before = Load(("a", "one\n"), ("b", "two\n")).Version;
        string after = Load(("a", "one\n"), ("b", "two!\n")).Version;

        after.ShouldNotBe(before);
    }

    [Fact]
    public void Version_changes_when_two_documents_swap_their_texts()
    {
        string before = Load(("a", "one\n"), ("b", "two\n")).Version;
        string after = Load(("a", "two\n"), ("b", "one\n")).Version;

        after.ShouldNotBe(before);
    }

    [Fact]
    public void Version_changes_when_a_title_changes()
    {
        string before = Load(("a", "one\n")).Version;
        WriteManifest(Entry("a", "one\n") with { Title = "Another title" });

        GuidanceCorpus.Load(_directory.Path).Version.ShouldNotBe(before);
    }

    [Theory]
    [InlineData("VAT")]
    [InlineData("vat ")]
    [InlineData("")]
    [InlineData("../vat")]
    public void An_id_the_database_could_take_for_another_is_refused(string id) =>
        Should
            .Throw<InvalidDataException>(() => GuidanceCorpus.Of([new CorpusDocument(Entry(id, "one\n"), "one\n")]))
            .Message.ShouldContain($"'{id}'");

    [Fact]
    public void A_corpus_of_nothing_is_refused() =>
        Should.Throw<InvalidDataException>(() => Load()).Message.ShouldContain("no document");

    [Fact]
    public void A_file_checked_out_with_CRLF_is_the_same_document()
    {
        string version = Load(("a", "one\ntwo\n")).Version;
        WriteDocument("a", "one\r\ntwo\r\n");

        GuidanceCorpus corpus = GuidanceCorpus.Load(_directory.Path);

        corpus.Version.ShouldBe(version);
        corpus.Documents.Single().Markdown.ShouldBe("one\ntwo\n");
    }

    [Fact]
    public void A_document_whose_hash_differs_from_the_manifest_is_refused()
    {
        Load(("a", "one\n"));
        WriteDocument("a", "edited by hand\n");

        Should.Throw<InvalidDataException>(() => GuidanceCorpus.Load(_directory.Path)).Message.ShouldContain("'a'");
    }

    [Fact]
    public void A_document_with_no_file_is_refused()
    {
        WriteManifest(Entry("missing", "one\n"));

        Should
            .Throw<InvalidDataException>(() => GuidanceCorpus.Load(_directory.Path))
            .Message.ShouldContain("'missing'");
    }

    [Fact]
    public void A_file_the_manifest_does_not_list_is_refused()
    {
        Load(("a", "one\n"));
        WriteDocument("stray", "not listed\n");

        Should.Throw<InvalidDataException>(() => GuidanceCorpus.Load(_directory.Path)).Message.ShouldContain("stray.md");
    }

    [Fact]
    public void Two_entries_with_one_id_are_refused()
    {
        WriteDocument("a", "one\n");
        WriteManifest(Entry("a", "one\n"), Entry("a", "one\n"));

        Should.Throw<InvalidDataException>(() => GuidanceCorpus.Load(_directory.Path)).Message.ShouldContain("'a'");
    }

    /// <summary>Else the next fetch would change every line of it.</summary>
    [Fact]
    public void The_committed_manifest_is_written_the_same_again()
    {
        string committed = File.ReadAllText(RepositoryRoot.Combine("data", "corpus", GuidanceCorpus.ManifestFile));

        List<ManifestEntry>? entries =
            JsonSerializer.Deserialize<List<ManifestEntry>>(committed, GuidanceCorpus.ManifestJson);

        $"{JsonSerializer.Serialize(entries, GuidanceCorpus.ManifestJson)}\n".ShouldBe(committed);
    }

    [Fact]
    public void Merge_holds_both_and_has_a_version_of_its_own()
    {
        GuidanceCorpus guidance = Load(("a", "one\n"));
        using TemporaryDirectory other = new();
        string markdown = "invented\n";
        File.WriteAllText(Path.Combine(other.Path, "b.md"), markdown);
        File.WriteAllText(
            Path.Combine(other.Path, GuidanceCorpus.ManifestFile),
            JsonSerializer.Serialize(new[] { Entry("b", markdown) }, GuidanceCorpus.ManifestJson));
        GuidanceCorpus adversarial = GuidanceCorpus.Load(other.Path);

        GuidanceCorpus merged = GuidanceCorpus.Merge(guidance, adversarial);

        merged.Documents.Select(d => d.Entry.Id).ShouldBe(["a", "b"]);
        merged.Version.ShouldNotBe(guidance.Version);
    }

    [Fact]
    public void Merge_refuses_two_documents_with_one_id()
    {
        GuidanceCorpus corpus = Load(("a", "one\n"));

        Should.Throw<InvalidDataException>(() => GuidanceCorpus.Merge(corpus, corpus)).Message.ShouldContain("'a'");
    }
}
