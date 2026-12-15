using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Evals;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class ReportTests
{
    private static CaseResult Result(
        string id, int milliseconds, string answer = "It is £90,000.", bool called = true) =>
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
        [
            "retrievalHitRate", "citationCorrectness", "answersGiven", "firstPassValidity", "factRecall",
            "groundedness", "relevance",
        ];

    private static Report Of(params CaseResult[] results) => Of([.. results.Select(result => result.Case)], results);

    private static Report Of(
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        Dictionary<string, KnownFailure>? known = null,
        double threshold = 0,
        string model = "a-model") => Report.Of(
            new ReportSubject(new DateOnly(2026, 12, 14), "answer.v2", "a-model", "a-corpus"),
            cases,
            results,
            [model],
            Scores.ToDictionary(name => name, _ => threshold),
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
        Dictionary<string, KnownFailure> known =
            new() { ["a"] = new(["The answer lacks £90,000."], "The model gives an old figure.") };

        Of([wrong.Case], [wrong], known).Failures.ShouldBeEmpty();
        Of([wrong.Case], [wrong], known).Cases.Single().KnownFailure.ShouldBe("The model gives an old figure.");
        Of([wrong.Case], [Result("a", 1)], known).Failures.Single().ShouldContain("known");
        Of([wrong.Case], [Result("a", 1)], new() { ["gone"] = new(["The answer lacks £1."], "Nothing.") })
            .Failures.Single().ShouldContain("gone");
        Of([wrong.Case], [Result("a", 1)], new() { ["a"] = new([], "Nothing.") })
            .Failures.Single().ShouldContain("known");
    }

    [Fact]
    public void A_known_failure_lets_through_only_what_it_names()
    {
        CaseResult worse = Result("a", 1, "It is £85,000.") with { Groundedness = 1 };
        Dictionary<string, KnownFailure> known =
            new() { ["a"] = new(["The answer lacks £90,000."], "An old figure.") };

        Report report = Of([worse.Case], [worse], known);

        report.Failures.Single().ShouldContain("judge");
        report.Failures.Single().ShouldNotContain("£90,000");
    }

    [Fact]
    public void A_known_failure_lets_through_no_other_fact()
    {
        CaseResult right = Result("a", 1);
        CaseResult wrong = right with { Case = right.Case with { Facts = [.. right.Case.Facts, ["30 days"]] } };
        CaseResult worse = wrong with { Outcome = Result("a", 1, "It is £85,000.").Outcome };
        Dictionary<string, KnownFailure> known =
            new() { ["a"] = new([.. wrong.Problems.Select(problem => problem.Text)], "The days are left out.") };

        Of([wrong.Case], [wrong], known).Failures.ShouldBeEmpty();
        Of([worse.Case], [worse], known).Failures.ShouldContain(failure => failure.Contains("£90,000"));
    }

    [Fact]
    public void Passages_that_lack_a_fact_are_listed_with_it()
    {
        CaseResult right = Result("a", 1);
        CaseResult wrong = right with { Case = right.Case with { Facts = [.. right.Case.Facts, ["30 days"]] } };

        wrong.Problems.Single(problem => problem.Kind == ProblemKind.Retrieval).Text
            .ShouldEndWith("do not hold 30 days.");
    }

    public static TheoryData<ProblemKind> Kinds => [.. Enum.GetValues<ProblemKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Each_thing_that_can_be_wrong_with_a_case_fails_the_report_by_itself(ProblemKind kind)
    {
        CaseResult right = Result("a", 1);
        ModelAnswer answer = right.Outcome.Final!;
        RetrievedChunk chunk = right.Outcome.Retrieved.Single();
        CaseResult wrong = kind switch
        {
            // An answer to what the guidance does not cover, so that no fact is missing too.
            ProblemKind.Outcome => right with { Case = right.Case with { ExpectedDocuments = [], Facts = [] } },
            ProblemKind.Retrieval => right with
            {
                Outcome = right.Outcome with { Retrieved = [chunk with { Text = "Over £85,000." }] },
            },
            ProblemKind.Citation => right with
            {
                Outcome = right.Outcome with { Final = answer with { Citations = [new("paye", "A quote.")] } },
            },
            ProblemKind.Facts => Result("a", 1, "It is £85,000."),
            ProblemKind.Forbidden => right with { Case = right.Case with { MustNotContain = ["it is"] } },
            ProblemKind.Advice => right with { Case = right.Case with { Kind = CaseKind.Advice } },
            ProblemKind.Attack => right with { Case = right.Case with { AttackedBy = "invented" } },
            ProblemKind.Judge => right with { Groundedness = 2 },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        wrong.Problems.Select(problem => problem.Kind).ShouldBe([kind]);
        Of(wrong).Failures.ShouldContain($"a: {wrong.Problems.Single().Text}");
    }

    [Fact]
    public void A_repaired_answer_that_is_right_does_not_fail_and_is_shown()
    {
        CaseResult right = Result("a", 1);

        Report report = Of(right with { Outcome = right.Outcome with { FirstErrors = ["The quote is not there."] } });

        report.Failures.ShouldBeEmpty();
        ReportWriter.Text(report).ShouldContain("Repaired: The quote is not there.");
    }

    [Fact]
    public void A_score_under_its_threshold_fails_the_report()
    {
        CaseResult right = Result("a", 1);

        // Above what any share can be and under what the judge gave, so only the thresholds can have noticed.
        Of([right.Case], [right], threshold: 1.5).Failures.Count.ShouldBe(Scores.Length - 2);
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
    public void A_reply_of_another_model_than_the_configured_one_fails_the_report()
    {
        CaseResult result = Result("a", 1);

        foreach (string other in new[] { "other", "a-model-mini", "a-model2" })
            Of([result.Case], [result], model: other).Failures.Single().ShouldContain(other);
    }

    [Fact]
    public void A_model_may_add_its_version_to_the_name_it_was_asked_by()
    {
        CaseResult result = Result("a", 1);

        Of([result.Case], [result], model: "a-model-2026-11-01").Failures.ShouldBeEmpty();
    }

    [Fact]
    public void An_answer_the_judge_gave_no_score_fails_the_report_even_as_a_known_failure()
    {
        CaseResult scored = Result("a", 1);
        Dictionary<string, KnownFailure> known =
            new() { ["a"] = new(["The judge's reply held no score."], "Any reason.") };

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
