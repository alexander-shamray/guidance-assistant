using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.Core.Answering;

/// <summary>Retrieves, asks, checks, and asks once more when the check fails.</summary>
public sealed class AnswerEngine(
    GuidanceRetriever retriever,
    PromptTemplate prompt,
    IChatClient chat,
    IOptions<AnswerOptions> options)
{
    private const string NotJson = "The reply was not valid JSON for the schema.";

    /// <param name="asOf">The date to answer for. Evaluation fixes it, so that a run can be repeated.</param>
    public async Task<AnswerOutcome> AnswerAsync(string question, DateOnly asOf, CancellationToken ct)
    {
        IReadOnlyList<RetrievedChunk> chunks = await retriever.SearchAsync(question, ct);
        UsageDetails usage = new();
        string model = chat.GetService<ChatClientMetadata>()?.DefaultModelId ?? "unknown";
        if (chunks.Count == 0)
            return new AnswerOutcome(AnswerKind.NotCovered, Final: null, First: null, [], chunks, usage, model);

        List<ChatMessage> messages = [.. prompt.Render(question, chunks, asOf)];
        Reply first = await AskAsync();
        Reply last = first;
        if (first.Errors.Count > 0)
        {
            messages.Add(new ChatMessage(ChatRole.Assistant, first.Text));
            messages.Add(prompt.RenderRepair(first.Errors));
            last = await AskAsync();
        }

        ModelAnswer? final = last.Errors.Count == 0 ? last.Answer : null;
        AnswerKind kind = final switch
        {
            null => AnswerKind.Invalid,
            { Covered: true } => AnswerKind.Answered,
            _ => AnswerKind.NotCovered,
        };

        return new AnswerOutcome(kind, final, first.Answer, first.Errors, chunks, usage, model);

        async Task<Reply> AskAsync()
        {
            ChatOptions settings = new() { Temperature = 0, MaxOutputTokens = options.Value.MaxOutputTokens };
            ChatResponse<ModelAnswer> response =
                await chat.GetResponseAsync<ModelAnswer>(messages, AnswerJson.Options, settings, cancellationToken: ct);

            model = response.ModelId ?? model;
            if (response.Usage is not null)
                usage.Add(response.Usage);

            return response.TryGetResult(out ModelAnswer? answer)
                ? new Reply(response.Text, answer, AnswerValidator.Validate(answer, chunks))
                : new Reply(response.Text, Answer: null, [NotJson]);
        }
    }

    private sealed record Reply(string Text, ModelAnswer? Answer, IReadOnlyList<string> Errors);
}
