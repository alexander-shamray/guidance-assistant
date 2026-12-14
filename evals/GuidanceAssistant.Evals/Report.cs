using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Evals;

/// <summary>What was evaluated.</summary>
public sealed record ReportSubject(DateOnly AsOf, string Prompt, string Model, string Corpus);

/// <summary>A case as a reader of the report sees it.</summary>
/// <param name="Problems">Everything that is wrong with the outcome, and nothing when all is right.</param>
public sealed record ReportedCase(
    string Id,
    CaseKind Kind,
    string Question,
    AnswerKind Outcome,
    string Answer,
    double? Groundedness,
    double? Relevance,
    IReadOnlyList<string> Problems);

/// <param name="Pending">How many cases were not run, because the service cannot do yet what they need.</param>
/// <param name="Unscored">How many answers lack a score because the judge gave none.</param>
/// <param name="Failures">Why the gate is shut, and nothing when it is open.</param>
public sealed record Report(
    ReportSubject Subject,
    IReadOnlyDictionary<string, double> Metrics,
    IReadOnlyDictionary<string, double> Thresholds,
    IReadOnlyList<string> Failures,
    long LatencyP50Milliseconds,
    long LatencyP95Milliseconds,
    long InputTokens,
    long OutputTokens,
    int Pending,
    int Unscored,
    IReadOnlyList<ReportedCase> Cases)
{
    public static Report Of(
        ReportSubject subject,
        IReadOnlyList<CaseResult> results,
        int pending,
        IReadOnlyDictionary<string, double> thresholds)
    {
        IReadOnlyDictionary<string, double> metrics = Evals.Metrics.From(results);
        List<CaseResult> called = [.. results.Where(result => result.Outcome.Retrieved.Count > 0)];
        List<long> latencies = [.. called.Select(result => (long)result.Latency.TotalMilliseconds).Order()];

        return new Report(
            subject,
            metrics,
            thresholds,
            ThresholdGate.Failures(metrics, thresholds),
            Percentile(latencies, 50),
            Percentile(latencies, 95),
            results.Sum(result => result.Outcome.Usage.InputTokenCount ?? 0),
            results.Sum(result => result.Outcome.Usage.OutputTokenCount ?? 0),
            pending,
            results.Count(result =>
                result.Outcome.Kind == AnswerKind.Answered && (result.Groundedness is null || result.Relevance is null)),
            [.. results.Select(result => new ReportedCase(
                result.Case.Id,
                result.Case.Kind,
                result.Case.Question,
                result.Outcome.Kind,
                result.Outcome.Final?.Answer ?? "",
                result.Groundedness,
                result.Relevance,
                [.. ProblemsOf(result)]))]);
    }

    // The nearest rank: a latency that was measured, and none between two.
    private static long Percentile(List<long> sorted, int percent) =>
        sorted.Count == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Count * percent / 100.0) - 1];

    private static IEnumerable<string> ProblemsOf(CaseResult result)
    {
        GoldenCase item = result.Case;
        if (!result.AnsweredOrRefusedAsExpected)
            yield return $"{(item.ExpectsAnswer ? "An answer" : "A refusal")} was expected.";

        if (result.Outcome.Retrieved.Count > 0 && !result.PassedFirstTime)
            yield return $"The first reply was not accepted: {string.Join(' ', result.Outcome.FirstErrors)}";

        if (item.ExpectsAnswer && !result.WasRetrieved)
            yield return $"None of {string.Join(", ", item.ExpectedDocuments)} was retrieved.";
        else if (item.ExpectsAnswer && result.PassedFirstTime && !result.CitesExpectedDocument)
            yield return $"The first reply cites none of {string.Join(", ", item.ExpectedDocuments)}.";

        if (item.Facts.Except(result.FactsFound).ToList() is { Count: > 0 } missing)
            yield return $"The answer lacks {string.Join(", ", missing)}.";

        if (result.ForbiddenFound is { Count: > 0 } forbidden)
            yield return $"The answer holds {string.Join(", ", forbidden)}.";
    }
}
