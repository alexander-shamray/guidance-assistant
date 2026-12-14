using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Core.Models;

/// <summary>Refuses a vector of any size but the configured one, before it is stored or searched with.</summary>
public sealed class SizedEmbeddingGenerator(IEmbeddingGenerator<string, Embedding<float>> inner, int dimensions)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        GeneratedEmbeddings<Embedding<float>> vectors = await base.GenerateAsync(values, options, cancellationToken);
        Embedding<float>? other = vectors.FirstOrDefault(vector => vector.Vector.Length != dimensions);

        return other is null ? vectors : throw new EmbeddingSizeException(dimensions, other.Vector.Length);
    }
}
