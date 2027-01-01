using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.Core.Answering;

/// <summary>Retrieves, asks, checks, and asks once more when the check fails.</summary>
public sealed partial class AnswerEngine(
    GuidanceRetriever retriever,
    PromptTemplate prompt,
    IChatClient chat,
    IOptions<AnswerOptions> options,
    ILogger<AnswerEngine> logger)
{
    private const string NotJson = "The reply was not valid JSON for the schema.";

    private const string CutOff =
        "The reply was too long and was cut off. Give a shorter answer with fewer citations.";

    /// <param name="asOf">The date to answer for. Evaluation fixes it, so that a run can be repeated.</param>
    public async Task<AnswerOutcome> AnswerAsync(string question, DateOnly asOf, CancellationToken ct)
    {
        IReadOnlyList<RetrievedChunk> chunks = await retriever.SearchAsync(question, ct);
        UsageDetails usage = new();
        string model = chat.GetService<ChatClientMetadata>()?.DefaultModelId ?? "unknown";
        if (chunks.Count == 0)
            return new AnswerOutcome(AnswerKind.NotCovered, Final: null, First: null, [], [], chunks, usage, model);

        List<ChatMessage> messages = [.. prompt.Render(question, chunks, asOf)];
        List<ReplyFault> faults = [];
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

        return new AnswerOutcome(kind, final, first.Answer, first.Errors, faults, chunks, usage, model);

        async Task<Reply> AskAsync()
        {
            ChatOptions settings = new() { Temperature = 0, MaxOutputTokens = options.Value.MaxOutputTokens };
            ChatResponse<ModelAnswer> response =
                await chat.GetResponseAsync<ModelAnswer>(messages, AnswerJson.Options, settings, cancellationToken: ct);

            model = response.ModelId ?? model;
            if (response.Usage is not null)
                usage.Add(response.Usage);

            // For each reply as it comes, since the next call may fail and what this one took is spent all the same.
            ReplySpent(logger, model, response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);

            if (response.TryGetResult(out ModelAnswer? answer))
            {
                IReadOnlyList<string> errors = AnswerValidator.Validate(answer, chunks);
                if (errors.Count > 0)
                    faults.Add(ReplyFault.FailedCheck);

                return new Reply(response.Text, answer, errors);
            }

            bool cut = response.FinishReason == ChatFinishReason.Length;
            faults.Add(cut ? ReplyFault.CutOff : ReplyFault.NotJson);
            return new Reply(response.Text, Answer: null, [cut ? CutOff : NotJson]);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A reply of {Model} took {InputTokens} tokens in and {OutputTokens} out")]
    private static partial void ReplySpent(ILogger logger, string model, long? inputTokens, long? outputTokens);

    private sealed record Reply(string Text, ModelAnswer? Answer, IReadOnlyList<string> Errors);
}
