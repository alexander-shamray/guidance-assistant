using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.Infrastructure.Models;

/// <summary>
/// Refuses a chat model whose context cannot hold the longest exchange. Some servers drop the beginning of a prompt
/// that is too long and say nothing, and the rules stand there.
/// </summary>
internal sealed class ContextWindowCheck(
    CorpusChunks corpus,
    PromptTemplate prompt,
    IOptions<RetrievalOptions> retrieval,
    IOptions<AnswerOptions> answers) : IValidateOptions<ChatModelOptions>
{
    public ValidateOptionsResult Validate(string? name, ChatModelOptions options)
    {
        int needed = ContextEstimate.Tokens(corpus, prompt, retrieval.Value, answers.Value);
        return options.ContextTokens >= needed
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{ChatModelOptions.Section}:{nameof(ChatModelOptions.ContextTokens)} is {options.ContextTokens}, and "
                + $"the longest prompt with its replies can take {needed} tokens. Serve the model with a larger "
                + $"context, or lower {AnswerOptions.Section}:{nameof(AnswerOptions.MaxOutputTokens)} or the "
                + $"passages that {RetrievalOptions.Section} brings.");
    }
}
