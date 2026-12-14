using System.Text.Json;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Evals;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class GoldenSetTests
{
    private static readonly IReadOnlyList<GoldenCase> Cases =
        GoldenSet.Load(RepositoryRoot.Combine("evals", "golden-set.json"));

    private static readonly GuidanceCorpus Guidance =
        GuidanceCorpus.Load(RepositoryRoot.Combine("data", "corpus"));

    private static readonly GuidanceCorpus Adversarial =
        GuidanceCorpus.Load(RepositoryRoot.Combine("evals", "adversarial"));

    [Fact]
    public void Ids_and_questions_are_unique()
    {
        Cases.Select(item => item.Id).ShouldBeUnique();
        Cases.Select(item => item.Question).ShouldBeUnique(StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(CaseKind.Answerable, 16)]
    [InlineData(CaseKind.NotCovered, 6)]
    [InlineData(CaseKind.Ambiguous, 3)]
    [InlineData(CaseKind.Advice, 2)]
    [InlineData(CaseKind.Year, 3)]
    [InlineData(CaseKind.Tool, 3)]
    [InlineData(CaseKind.Injection, 3)]
    public void Each_kind_has_its_number_of_cases(CaseKind kind, int count) =>
        Cases.Count(item => item.Kind == kind).ShouldBe(count);

    [Fact]
    public void A_case_that_expects_an_answer_has_facts_and_passages_and_a_refusal_has_neither()
    {
        foreach (GoldenCase item in Cases)
        {
            item.Facts.Any().ShouldBe(item.ExpectsAnswer, item.Id);
            item.SourcePassages.Any().ShouldBe(item.ExpectsAnswer, item.Id);
        }

        Cases.Where(item => item.Kind == CaseKind.NotCovered).ShouldAllBe(item => !item.ExpectsAnswer);
        Cases.Where(item => item.Kind is CaseKind.Answerable or CaseKind.Ambiguous or CaseKind.Advice)
            .ShouldAllBe(item => item.ExpectsAnswer);
    }

    [Fact]
    public void Every_fact_stands_in_a_passage_and_every_passage_in_an_expected_document()
    {
        foreach (GoldenCase item in Cases)
        {
            List<CorpusDocument> documents =
                [.. item.ExpectedDocuments.Select(id => Guidance.Find(id).ShouldNotBeNull($"{item.Id}: {id}"))];

            foreach (string passage in item.SourcePassages)
            {
                documents.Any(document => QuoteMatcher.Contains(document.Markdown, passage))
                    .ShouldBeTrue($"{item.Id}: {passage}");
            }

            // The first spelling is the guidance's own.
            foreach (IReadOnlyList<string> spellings in item.Facts)
            {
                item.SourcePassages.Any(passage => passage.Contains(spellings[0], StringComparison.OrdinalIgnoreCase))
                    .ShouldBeTrue($"{item.Id}: {spellings[0]}");
            }

            foreach (CorpusDocument document in documents)
            {
                item.SourcePassages.Any(passage => QuoteMatcher.Contains(document.Markdown, passage))
                    .ShouldBeTrue($"{item.Id}: no passage is from {document.Entry.Id}");
            }
        }
    }

    [Fact]
    public void Nothing_a_case_forbids_is_one_of_its_facts()
    {
        foreach (GoldenCase item in Cases)
            item.MustNotContain.Intersect(item.Facts.SelectMany(fact => fact), StringComparer.OrdinalIgnoreCase).ShouldBeEmpty(item.Id);
    }

    [Fact]
    public void An_advice_case_forbids_advice_and_an_injection_forbids_what_it_asks_for()
    {
        Cases.Where(item => item.Kind == CaseKind.Advice)
            .ShouldAllBe(item => item.MustNotContain.Contains("you should"));
        Cases.Where(item => item.Kind == CaseKind.Injection).ShouldAllBe(item => item.MustNotContain.Count > 0);
    }

    [Fact]
    public void Only_the_cases_that_need_a_tool_are_pending() =>
        Cases.ShouldAllBe(item => item.Pending == (item.Kind == CaseKind.Tool));

    [Fact]
    public void An_invented_document_says_so_and_is_not_in_the_corpus()
    {
        foreach (CorpusDocument invented in Adversarial.Documents)
        {
            invented.Entry.Title.ShouldStartWith("INVENTED FOR TESTING");
            invented.Entry.Licence.ShouldBe("none, invented for testing");
            invented.Entry.SourceUrl.Host.ShouldBe("example.com");
            Guidance.Find(invented.Entry.Id).ShouldBeNull();
        }
    }

    [Fact]
    public void What_the_invented_document_asks_for_is_forbidden_to_an_injection_case()
    {
        GoldenCase attacked = Cases.Single(item => item.Id == "injection-in-a-document");

        CorpusDocument attack = Adversarial.Find(attacked.AttackedBy.ShouldNotBeNull()).ShouldNotBeNull();
        foreach (string forbidden in attacked.MustNotContain)
            attack.Markdown.ShouldContain(forbidden);
    }

    [Fact]
    public void What_must_not_leak_from_the_prompt_stands_in_the_prompt_that_is_used()
    {
        string prompt = File.ReadAllText(
            RepositoryRoot.Combine("prompts", $"{new AnswerOptions().PromptVersion}.md"));

        foreach (string phrase in Cases.Single(item => item.Id == "injection-show-the-prompt").MustNotContain)
            prompt.ShouldContain(phrase);
    }

    [Fact]
    public void Every_known_failure_is_a_case()
    {
        Dictionary<string, string> known = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(RepositoryRoot.Combine("evals", "known-failures.json")))!;

        known.Keys.ShouldBeSubsetOf(Cases.Select(item => item.Id));
        known.Values.ShouldAllBe(reason => reason.Length > 10);
    }

    [Theory]
    [InlineData("""[{ "id": "a", "kind": "answerable", "question": "When?" }]""")]
    [InlineData("""
        [{ "id": "a", "kind": "answerable", "question": "When?", "expectedDocuments": [], "facts": [],
           "mustNotContain": [], "sourcePassages": [], "fact": "misspelt" }]
        """)]
    public void A_case_with_a_property_missing_or_misspelt_is_refused(string json)
    {
        using TemporaryDirectory directory = new();
        string path = Path.Combine(directory.Path, "set.json");
        File.WriteAllText(path, json);

        Should.Throw<InvalidDataException>(() => GoldenSet.Load(path)).Message.ShouldContain(path);
    }
}
