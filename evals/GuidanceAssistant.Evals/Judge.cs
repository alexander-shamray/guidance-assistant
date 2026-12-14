using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Evals.Recording;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;

namespace GuidanceAssistant.Evals;

/// <summary>Asks a model how well an answer rests on its passages, and how well it meets the question.</summary>
public sealed class Judge(RecordingChatClient model)
{
    private readonly ChatConfiguration _model = new(new AskingForTheScore(model));
    private readonly GroundednessEvaluator _groundedness = new();
    private readonly RelevanceEvaluator _relevance = new();

    /// <summary>Each from 1 to 5, and null where the model's reply held no score.</summary>
    public async Task<(double? Groundedness, double? Relevance)> ScoreAsync(
        string caseId,
        string question,
        string answer,
        IReadOnlyList<RetrievedChunk> passages,
        CancellationToken ct)
    {
        model.Subject = caseId;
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

    /// <summary>
    /// The evaluators read the score from a tag of this name, and a small model sometimes gives it another. It is
    /// then asked for the tag alone, once.
    /// </summary>
    private sealed class AskingForTheScore(IChatClient model) : DelegatingChatClient(model)
    {
        private const string Tag = "<S2>";

        public override async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            List<ChatMessage> asked = [.. messages];
            ChatResponse reply = await base.GetResponseAsync(asked, options, cancellationToken);
            if (reply.Text.Contains(Tag, StringComparison.Ordinal))
                return reply;

            asked.Add(new ChatMessage(ChatRole.Assistant, reply.Text));
            asked.Add(new ChatMessage(
                ChatRole.User, $"Your reply has no {Tag} tag. Reply with your score alone, such as {Tag}1</S2>."));
            return await base.GetResponseAsync(asked, options, cancellationToken);
        }
    }
}
