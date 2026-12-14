using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Evals;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class ReportTests
{
    private static CaseResult Result(string id, int milliseconds, string answer = "It is £90,000.", bool called = true) =>
        new(
            new GoldenCase(
                id,
                CaseKind.Answerable,
                "Is it <b>bold</b>?",
                ["vat"],
                [["£90,000"]],
                MustNotContain: [],
                SourcePassages: [],
                Reviewed: true),
            new AnswerOutcome(
                AnswerKind.Answered,
                new ModelAnswer(true, answer, Confidence.High, [new ModelCitation("vat", "A quote.")]),
                new ModelAnswer(true, answer, Confidence.High, [new ModelCitation("vat", "A quote.")]),
                FirstErrors: [],
                Faults: [],
                called ? [new RetrievedChunk("vat", "Heading", "Over £90,000.", Distance: 0.2)] : [],
                new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10 },
                "a-model"),
            Groundedness: 5,
            Relevance: 5,
            TimeSpan.FromMilliseconds(milliseconds));

    // Low enough for every score, so that what fails a report here is the case itself.
    private static readonly string[] Scores =
        ["retrievalHitRate", "citationCorrectness", "answersGiven", "firstPassValidity", "factRecall", "groundedness", "relevance"];

    private static Report Of(params CaseResult[] results) => Of([.. results.Select(result => result.Case)], results);

    private static Report Of(
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        Dictionary<string, string>? known = null) => Report.Of(
            new ReportSubject(new DateOnly(2026, 12, 14), "answer.v1", "a-corpus"),
            cases,
            results,
            Scores.ToDictionary(name => name, _ => 0.0),
            known ?? []);

    [Fact]
    public void Latency_is_the_nearest_rank_over_the_cases_where_the_model_was_called()
    {
        CaseResult[] called = [.. Enumerable.Range(1, 20).Select(n => Result($"case-{n}", n * 100))];

        Report report = Of([.. called, Result("not-called", 0, called: false)]);

        report.LatencyP50Milliseconds.ShouldBe(1000);
        report.LatencyP95Milliseconds.ShouldBe(1900);
        report.InputTokens.ShouldBe(2100);
        report.OutputTokens.ShouldBe(210);
    }

    [Fact]
    public void A_case_is_listed_with_what_is_wrong_with_it_and_only_then()
    {
        Report report = Of(Result("right", 1), Result("wrong", 1, "It is £85,000."));

        report.Cases.Single(item => item.Id == "right").Problems.ShouldBeEmpty();
        report.Cases.Single(item => item.Id == "wrong").Problems.Single().ShouldContain("£90,000");
    }

    [Fact]
    public void A_run_that_is_right_passes()
    {
        Report report = Of(Result("right", 1));

        report.Failures.ShouldBeEmpty();
        report.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void One_wrong_case_fails_the_report_however_good_the_scores_are()
    {
        Report report = Of(Result("right", 1), Result("wrong", 1, "It is £85,000."));

        report.Failures.Single().ShouldContain("wrong");
        report.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_known_failure_passes_until_the_case_is_right_again()
    {
        CaseResult wrong = Result("a", 1, "It is £85,000.");
        Dictionary<string, string> known = new() { ["a"] = "The model gives an old figure." };

        Of([wrong.Case], [wrong], known).Failures.ShouldBeEmpty();
        Of([wrong.Case], [wrong], known).Cases.Single().KnownFailure.ShouldBe("The model gives an old figure.");
        Of([wrong.Case], [Result("a", 1)], known).Failures.Single().ShouldContain("known");
        Of([wrong.Case], [Result("a", 1)], new() { ["gone"] = "Nothing." }).Failures.Single().ShouldContain("gone");
    }

    [Fact]
    public void A_case_that_was_not_run_fails_unless_it_is_pending()
    {
        CaseResult run = Result("run", 1);
        GoldenCase skipped = run.Case with { Id = "skipped" };

        Of([run.Case, skipped], [run]).Failures.Single().ShouldContain("skipped");
        Report report = Of([run.Case, skipped with { Pending = true }], [run]);
        report.Failures.ShouldBeEmpty();
        report.Pending.ShouldBe(1);
    }

    [Fact]
    public void Scores_do_not_count_while_a_case_is_unchecked()
    {
        CaseResult result = Result("a", 1);

        Report report = Of(result with { Case = result.Case with { Reviewed = false } });

        report.Unreviewed.ShouldBe(["a"]);
        report.ExitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData(3.0, 5.0, 0)]
    [InlineData(2.0, 5.0, 1)]
    [InlineData(5.0, 2.0, 1)]
    public void An_answer_the_judge_marks_under_3_is_wrong(double groundedness, double relevance, int problems) =>
        Of(Result("a", 1) with { Groundedness = groundedness, Relevance = relevance })
            .Cases.Single().Problems.Count.ShouldBe(problems);

    [Fact]
    public void The_models_named_are_those_that_answered()
    {
        CaseResult result = Result("a", 1);

        Of(result, result with { Case = result.Case with { Id = "b" }, Outcome = result.Outcome with { Model = "other" } })
            .Models.ShouldBe(["a-model", "other"]);
    }

    [Fact]
    public void An_answer_the_judge_gave_no_score_fails_the_report_even_as_a_known_failure()
    {
        CaseResult scored = Result("a", 1);
        Dictionary<string, string> known = new() { ["a"] = "Any reason." };

        foreach (CaseResult unscored in new[] { scored with { Relevance = null }, scored with { Groundedness = null } })
        {
            Report report = Of([scored.Case], [unscored], known);
            report.Failures.ShouldContain(failure => failure.Contains("judge"));
            report.ExitCode.ShouldBe(1);
        }
    }

    [Fact]
    public void Every_failure_is_printed_and_on_the_page()
    {
        Report report = Of(Result("wrong", 1, "It is £85,000."));

        ReportWriter.Text(report).ShouldContain($"FAILED: {report.Failures.Single()}");
        ReportWriter.Html(report).ShouldContain("wrong:");
    }

    [Fact]
    public void A_page_shows_what_a_model_wrote_as_text()
    {
        string page = ReportWriter.Html(Of(Result("wrong", 1, "<script>alert(1)</script>")));

        page.ShouldNotContain("<script>");
        page.ShouldNotContain("<b>bold");
        page.ShouldContain("&lt;script&gt;");
    }
}
