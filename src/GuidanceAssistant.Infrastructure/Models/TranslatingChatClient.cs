using GuidanceAssistant.Core.Models;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Infrastructure.Models;

/// <summary>Says "unavailable" in the terms of this service, whichever way the client says it.</summary>
internal sealed class TranslatingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.GetResponseAsync(messages, options, cancellationToken);
        }
        catch (Exception failure) when (ModelFailures.IsCancelled(failure, cancellationToken))
        {
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
        }
        catch (Exception failure) when (ModelFailures.IsPromptTooLong(failure))
        {
            throw new ModelUnavailableException(
                "The question and the passages found for it are more than the language model can read at once. "
                + "A shorter question may help.",
                failure);
        }
        catch (Exception failure) when (ModelFailures.IsUnavailable(failure, cancellationToken))
        {
            throw new ModelUnavailableException("The language model is not available.", failure);
        }
    }
}
