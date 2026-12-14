using GuidanceAssistant.Core.Models;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Infrastructure.Models;

/// <summary>Says "unavailable" in the terms of this service, whichever way the client says it.</summary>
internal sealed class TranslatingEmbeddingGenerator(IEmbeddingGenerator<string, Embedding<float>> inner)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.GenerateAsync(values, options, cancellationToken);
        }
        catch (Exception failure) when (ModelFailures.IsCancelled(failure, cancellationToken))
        {
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
        }
        catch (Exception failure) when (ModelFailures.IsUnavailable(failure, cancellationToken))
        {
            throw new ModelUnavailableException("The embedding model is not available.", failure);
        }
    }
}
