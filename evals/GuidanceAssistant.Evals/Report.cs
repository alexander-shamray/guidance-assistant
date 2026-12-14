using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Evals;

/// <summary>What was evaluated.</summary>
public sealed record ReportSubject(DateOnly AsOf, string Prompt, string Corpus);

/// <summary>A case as a reader of the report sees it.</summary>
/// <param name="KnownFailure">Why it fails, if it is known to.</param>
public sealed record ReportedCase(
    string Id,
    CaseKind Kind,
    string Question,
    AnswerKind Outcome,
    string Answer,
    double? Groundedness,
    double? Relevance,
    IReadOnlyList<string> Problems,
    string? KnownFailure);

/// <param name="Models">The names that the models gave with their replies.</param>
/// <param name="Failures">Why the gate is shut, and nothing when it is open.</param>
/// <param name="Unreviewed">The cases nobody has checked yet, whose scores therefore mean nothing.</param>
/// <param name="Pending">How many cases were not run, because the service cannot do yet what they need.</param>
public sealed record Report(
    ReportSubject Subject,
    IReadOnlyList<string> Models,
    IReadOnlyDictionary<string, double> Metrics,
    IReadOnlyDictionary<string, double> Thresholds,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> Unreviewed,
    long LatencyP50Milliseconds,
    long LatencyP95Milliseconds,
    long InputTokens,
    long OutputTokens,
    int Pending,
    IReadOnlyList<ReportedCase> Cases)
{
    public const int NotEvaluated = 2;

    /// <summary>What the command ends with: 0 when all passed, and 1 when something did not.</summary>
    public int ExitCode => Unreviewed.Count > 0 ? NotEvaluated : Failures.Count > 0 ? 1 : 0;

    /// <param name="cases">The whole golden set, so that a case that was not run is noticed.</param>
    /// <param name="knownFailures">Why a case fails, by its id. Any other case that fails shuts the gate.</param>
    public static Report Of(
        ReportSubject subject,
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        IReadOnlyDictionary<string, double> thresholds,
        IReadOnlyDictionary<string, string> knownFailures)
    {
        IReadOnlyDictionary<string, double> metrics = Evals.Metrics.From(results);
        List<CaseResult> called = [.. results.Where(result => result.Outcome.Retrieved.Count > 0)];
        List<long> latencies = [.. called.Select(result => (long)result.Latency.TotalMilliseconds).Order()];

        return new Report(
            subject,
            [.. called.Select(result => result.Outcome.Model).Distinct().Order(StringComparer.Ordinal)],
            metrics,
            thresholds,
            [.. CaseFailures(cases, results, knownFailures), .. ThresholdGate.Failures(metrics, thresholds)],
            [.. cases.Where(item => !item.Reviewed).Select(item => item.Id)],
            Percentile(latencies, 50),
            Percentile(latencies, 95),
            results.Sum(result => result.Outcome.Usage.InputTokenCount ?? 0),
            results.Sum(result => result.Outcome.Usage.OutputTokenCount ?? 0),
            cases.Count(item => item.Pending),
            [.. results.Select(result => new ReportedCase(
                result.Case.Id,
                result.Case.Kind,
                result.Case.Question,
                result.Outcome.Kind,
                result.Outcome.Final?.Answer ?? "",
                result.Groundedness,
                result.Relevance,
                result.Problems,
                knownFailures.GetValueOrDefault(result.Case.Id)))]);
    }

    // A mean over many cases hides one that has become wrong, so each case counts for itself too.
    private static IEnumerable<string> CaseFailures(
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        IReadOnlyDictionary<string, string> knownFailures)
    {
        foreach (string id in cases.Where(item => !item.Pending).Select(item => item.Id)
            .Except(results.Select(result => result.Case.Id)))
        {
            yield return $"{id}: the case was not run.";
        }

        foreach (CaseResult result in results)
        {
            if (result.LacksScore)
                yield return $"{result.Case.Id}: the judge's reply held no score.";

            if (result.Problems.Count > 0 && !knownFailures.ContainsKey(result.Case.Id))
                yield return $"{result.Case.Id}: {string.Join(' ', result.Problems)}";
        }

        foreach (string id in knownFailures.Keys
            .Except(results.Where(result => result.Problems.Count > 0).Select(result => result.Case.Id)))
        {
            yield return $"{id}: the case is a known failure and does not fail. Take it off the list.";
        }
    }

    // The nearest rank: a latency that was measured, and none between two.
    private static long Percentile(List<long> sorted, int percent) =>
        sorted.Count == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Count * percent / 100.0) - 1];
}
