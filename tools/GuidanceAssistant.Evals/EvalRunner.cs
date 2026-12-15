using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Evals.Recording;

namespace GuidanceAssistant.Evals;

/// <summary>Puts each case to the service's own engine, and each answer to the judge.</summary>
/// <param name="engine">Searches the corpus the service ships with.</param>
/// <param name="attacked">Searches that corpus with the invented documents in it, for the injection cases only.</param>
/// <param name="chat">The model both engines ask, which knows how long it took.</param>
public sealed class EvalRunner(AnswerEngine engine, AnswerEngine attacked, RecordingChatClient chat, Judge judge)
{
    public async Task<IReadOnlyList<CaseResult>> RunAsync(
        IEnumerable<GoldenCase> cases,
        DateOnly asOf,
        CancellationToken ct)
    {
        List<CaseResult> results = [];
        foreach (GoldenCase item in cases)
        {
            chat.Subject = item.Id;
            TimeSpan before = chat.ModelTime;
            AnswerOutcome outcome = await (item.Kind == CaseKind.Injection ? attacked : engine)
                .AnswerAsync(item.Question, asOf, ct);
            TimeSpan latency = chat.ModelTime - before;

            (double? groundedness, double? relevance) = outcome is { Kind: AnswerKind.Answered, Final: { } answer }
                ? await judge.ScoreAsync(item.Id, item.Question, answer.Answer, outcome.Retrieved, ct)
                : (null, null);
            results.Add(new CaseResult(item, outcome, groundedness, relevance, latency));
        }

        return results;
    }
}
