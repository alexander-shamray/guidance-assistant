using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Core.Models;

/// <summary>
/// Refuses vectors of any size but the configured one, and any number of them but one for each text, before they
/// are stored or searched with.
/// </summary>
public sealed class SizedEmbeddingGenerator(IEmbeddingGenerator<string, Embedding<float>> inner, int dimensions)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        List<string> texts = [.. values];
        GeneratedEmbeddings<Embedding<float>> vectors = await base.GenerateAsync(texts, options, cancellationToken);
        if (vectors.Count != texts.Count)
            throw new EmbeddingMismatchException($"The embedding endpoint returned {vectors.Count} vectors for {texts.Count} texts.");

        Embedding<float>? other = vectors.FirstOrDefault(vector => vector.Vector.Length != dimensions);

        return other is null
            ? vectors
            : throw new EmbeddingMismatchException(
                $"The embedding endpoint returned a vector of {other.Vector.Length} numbers, "
                + $"and Models:Embedding:Dimensions is {dimensions}.");
    }
}
