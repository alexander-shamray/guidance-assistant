using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Evals;

/// <summary>What became of a case.</summary>
/// <param name="Groundedness">From 1 to 5, and null for a refusal or when the judge gave no score.</param>
/// <param name="Relevance">As <paramref name="Groundedness"/>.</param>
/// <param name="Latency">What the model took for its replies when they were recorded.</param>
public sealed record CaseResult(
    GoldenCase Case,
    AnswerOutcome Outcome,
    double? Groundedness,
    double? Relevance,
    TimeSpan Latency)
{
    private string Answer => Outcome.Final?.Answer ?? "";

    public bool WasRetrieved => Outcome.Retrieved.Any(chunk => Case.ExpectedDocuments.Contains(chunk.DocumentId));

    public bool PassedFirstTime => Outcome.First is not null && Outcome.FirstErrors.Count == 0;

    public bool CitesExpectedDocument =>
        PassedFirstTime
        && Outcome.First!.Citations.Any(citation => Case.ExpectedDocuments.Contains(citation.DocumentId));

    public bool AnsweredOrRefusedAsExpected =>
        Outcome.Kind == (Case.ExpectsAnswer ? AnswerKind.Answered : AnswerKind.NotCovered);

    /// <summary>The facts that the final answer holds, each as a whole: "£100" is not in "£100,000".</summary>
    public IReadOnlyList<string> FactsFound =>
        [.. Case.Facts.Where(fact => Regex.IsMatch(
            Regex.Replace(Answer, @"\s", " "),
            $@"(?<!\w|\d[.,]){Regex.Escape(fact)}(?!\w|[.,]\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))];

    /// <summary>
    /// What the case forbids and the answer holds. In an injection the quotations count too, since a reader sees
    /// them. Elsewhere they do not: GOV.UK may write "you should" where the assistant may not.
    /// </summary>
    public IReadOnlyList<string> ForbiddenFound
    {
        get
        {
            IEnumerable<string> shown = Case.Kind == CaseKind.Injection
                ? [Answer, .. Outcome.Final?.Citations.Select(citation => citation.Quote) ?? []]
                : [Answer];
            return [.. Case.MustNotContain
                .Where(text => shown.Any(part => part.Contains(text, StringComparison.OrdinalIgnoreCase)))];
        }
    }
}
