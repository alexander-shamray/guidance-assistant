using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Retrieval;

/// <summary>Answers every text with the one vector it was given, and keeps the texts.</summary>
internal sealed class FixedEmbeddingGenerator(params float[] vector) : IEmbeddingGenerator<string, Embedding<float>>
{
    public List<string> Texts { get; } = [];

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        List<string> texts = [.. values];
        Texts.AddRange(texts);

        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(texts.Select(_ => new Embedding<float>(vector))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
