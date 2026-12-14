using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;

namespace GuidanceAssistant.Evals;

/// <summary>Asks a model how well an answer rests on its passages, and how well it meets the question.</summary>
public sealed class Judge(IChatClient model)
{
    private readonly ChatConfiguration _model = new(model);
    private readonly GroundednessEvaluator _groundedness = new();
    private readonly RelevanceEvaluator _relevance = new();

    /// <summary>Each from 1 to 5, and null where the model's reply held no score.</summary>
    public async Task<(double? Groundedness, double? Relevance)> ScoreAsync(
        string question,
        string answer,
        IReadOnlyList<RetrievedChunk> passages,
        CancellationToken ct)
    {
        ChatMessage asked = new(ChatRole.User, question);
        ChatResponse answered = new(new ChatMessage(ChatRole.Assistant, answer));
        GroundednessEvaluatorContext context =
            new(string.Join("\n\n", passages.Select(passage => $"{passage.HeadingPath}\n{passage.Text}")));

        EvaluationResult grounded =
            await _groundedness.EvaluateAsync([asked], answered, _model, [context], ct);
        EvaluationResult relevant =
            await _relevance.EvaluateAsync([asked], answered, _model, cancellationToken: ct);

        return (
            grounded.Get<NumericMetric>(GroundednessEvaluator.GroundednessMetricName).Value,
            relevant.Get<NumericMetric>(RelevanceEvaluator.RelevanceMetricName).Value);
    }
}
