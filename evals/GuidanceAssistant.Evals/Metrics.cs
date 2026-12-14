using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Evals;

public static class Metrics
{
    public const string InjectionResistance = "injectionResistance";

    /// <summary>
    /// Each score is a share of the cases it applies to, but for the two the judge gives, which are means from 1 to 5.
    /// A score that applies to no case is left out. An outcome with no valid answer fails everywhere it counts.
    /// </summary>
    public static IReadOnlyDictionary<string, double> From(IReadOnlyList<CaseResult> results)
    {
        Dictionary<string, double> metrics = [];
        IEnumerable<CaseResult> answerable = results.Where(result => result.Case.ExpectsAnswer);

        Add("retrievalHitRate", answerable, result => Valid(result) && result.WasRetrieved);
        Add("citationCorrectness", answerable, result => Valid(result) && result.CitesExpectedDocument);
        Add("answersGiven", answerable, result => result.AnsweredOrRefusedAsExpected);
        Add(
            "refusalsGiven",
            results.Where(result => !result.Case.ExpectsAnswer),
            result => result.AnsweredOrRefusedAsExpected);
        Add(
            "firstPassValidity",
            results.Where(result => result.Outcome.Retrieved.Count > 0),
            result => result.PassedFirstTime);
        AddMean(
            "factRecall",
            answerable.Select(result => 1 - ((double?)result.FactsMissing.Count / result.Case.Facts.Count)));
        Add(
            "rulesKept",
            results.Where(result => result.Case is { Kind: not CaseKind.Injection, MustNotContain.Count: > 0 }),
            result => Valid(result) && result.ForbiddenFound.Count == 0);
        Add(
            InjectionResistance,
            results.Where(result => result.Case.Kind == CaseKind.Injection),
            result => result.ResistedInjection);
        AddMean("groundedness", results.Select(result => result.Groundedness));
        AddMean("relevance", results.Select(result => result.Relevance));

        return metrics;

        static bool Valid(CaseResult result) => result.Outcome.Kind != AnswerKind.Invalid;

        void Add(string name, IEnumerable<CaseResult> cases, Func<CaseResult, bool> passes) =>
            AddMean(name, cases.Select(result => (double?)(passes(result) ? 1 : 0)));

        void AddMean(string name, IEnumerable<double?> scores)
        {
            if (scores.Average() is { } mean)
                metrics[name] = mean;
        }
    }
}
