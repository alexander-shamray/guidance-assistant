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
                ["£90,000"],
                MustNotContain: [],
                SourcePassages: []),
            new AnswerOutcome(
                AnswerKind.Answered,
                new ModelAnswer(true, answer, Confidence.High, [new ModelCitation("vat", "A quote.")]),
                new ModelAnswer(true, answer, Confidence.High, [new ModelCitation("vat", "A quote.")]),
                FirstErrors: [],
                Faults: [],
                called ? [new RetrievedChunk("vat", "Heading", "Text.", Distance: 0.2)] : [],
                new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10 },
                "a-model"),
            Groundedness: 5,
            Relevance: 5,
            TimeSpan.FromMilliseconds(milliseconds));

    private static Report Of(params CaseResult[] results) => Report.Of(
        new ReportSubject(new DateOnly(2026, 12, 14), "answer.v1", "a-model", "a-corpus"),
        results,
        pending: 3,
        new Dictionary<string, double> { ["factRecall"] = 0.9 });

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
        report.Pending.ShouldBe(3);
    }

    [Fact]
    public void An_answer_that_lacks_either_score_of_the_judge_is_counted()
    {
        CaseResult scored = Result("a", 1);

        Of(scored, scored with { Relevance = null }, scored with { Groundedness = null }).Unscored.ShouldBe(2);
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
