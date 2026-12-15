using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Evals;

/// <summary>What was evaluated.</summary>
/// <param name="Model">The model that is configured, which the replies have to come from.</param>
public sealed record ReportSubject(DateOnly AsOf, string Prompt, string Model, string Corpus);

/// <summary>A case as a reader of the report sees it.</summary>
/// <param name="FirstErrors">Why the first reply was sent back, and nothing when it was not.</param>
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
    IReadOnlyList<string> FirstErrors,
    string? KnownFailure);

/// <summary>A case that is wrong and is let through.</summary>
/// <param name="Problems">
/// What is wrong with it, word for word as the report says it. Anything else that goes wrong shuts the gate, and so
/// does one more missing fact.
/// </param>
public sealed record KnownFailure(IReadOnlyList<string> Problems, string Reason);

/// <param name="Models">The names that came with the replies, the judge's among them.</param>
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
    /// <param name="models">The names that came with the replies.</param>
    /// <param name="knownFailures">By the case's id. Any other case that fails shuts the gate.</param>
    public static Report Of(
        ReportSubject subject,
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        IReadOnlyCollection<string> models,
        IReadOnlyDictionary<string, double> thresholds,
        IReadOnlyDictionary<string, KnownFailure> knownFailures)
    {
        IReadOnlyDictionary<string, double> metrics = Evals.Metrics.From(results);
        List<CaseResult> called = [.. results.Where(result => result.Outcome.Retrieved.Count > 0)];
        List<long> latencies = [.. called.Select(result => (long)result.Latency.TotalMilliseconds).Order()];

        return new Report(
            subject,
            [.. models],
            metrics,
            thresholds,
            [
                // A server may add the day of the version, gpt-4.1-2025-04-14, and gpt-4.1-mini is another model.
                .. models
                    .Where(name =>
                        !Regex.IsMatch(name, $@"^{Regex.Escape(subject.Model)}(-\d{{4}}-?\d{{2}}-?\d{{2}})?$"))
                    .Select(name => $"{name} gave replies, and {subject.Model} is configured."),
                .. CaseFailures(cases, results, knownFailures),
                .. ThresholdGate.Failures(metrics, thresholds),
            ],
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
                [.. result.Problems.Select(problem => problem.Text)],
                result.Outcome.FirstErrors,
                knownFailures.GetValueOrDefault(result.Case.Id)?.Reason))]);
    }

    // A mean over many cases hides one that has become wrong, so each case counts for itself too.
    private static IEnumerable<string> CaseFailures(
        IReadOnlyList<GoldenCase> cases,
        IReadOnlyList<CaseResult> results,
        IReadOnlyDictionary<string, KnownFailure> knownFailures)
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

            IReadOnlyList<string> known = knownFailures.GetValueOrDefault(result.Case.Id)?.Problems ?? [];
            List<string> unknown = [.. result.Problems.Select(problem => problem.Text).Except(known)];
            if (unknown.Count > 0)
                yield return $"{result.Case.Id}: {string.Join(' ', unknown)}";
        }

        foreach ((string id, KnownFailure known) in knownFailures)
        {
            IEnumerable<string> found = results
                .Where(result => result.Case.Id == id)
                .SelectMany(result => result.Problems)
                .Select(problem => problem.Text);
            List<string> gone = [.. known.Problems.Except(found)];
            if (gone.Count > 0 || known.Problems.Count == 0)
                yield return
                    $"{id}: the known failure does not happen ({string.Join(' ', gone)}). Correct the list.";
        }
    }

    // The nearest rank: a latency that was measured, and none between two.
    private static long Percentile(List<long> sorted, int percent) =>
        sorted.Count == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Count * percent / 100.0) - 1];
}
