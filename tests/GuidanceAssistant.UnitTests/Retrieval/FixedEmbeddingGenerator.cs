using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Retrieval;

/// <summary>Answers each text with the vector it was told to, one for all or one for each, and keeps the texts.</summary>
internal class FixedEmbeddingGenerator(Func<string, float[]> vectorOf) : IEmbeddingGenerator<string, Embedding<float>>
{
    public FixedEmbeddingGenerator(params float[] vector)
        : this(_ => vector)
    {
    }

    public List<string> Texts { get; } = [];

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        List<string> texts = [.. values];
        Texts.AddRange(texts);

        return Task.FromResult(
            new GeneratedEmbeddings<Embedding<float>>(texts.Select(text => new Embedding<float>(vectorOf(text)))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
