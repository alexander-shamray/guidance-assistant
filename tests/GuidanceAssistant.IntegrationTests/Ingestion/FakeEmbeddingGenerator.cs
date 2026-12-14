using Microsoft.Extensions.AI;

namespace GuidanceAssistant.IntegrationTests.Ingestion;

/// <summary>Gives equal texts equal vectors and different texts unrelated ones, and keeps what it was sent.</summary>
internal sealed class FakeEmbeddingGenerator(int dimensions) : IEmbeddingGenerator<string, Embedding<float>>
{
    public List<string> Texts { get; } = [];

    /// <summary>The number of the call that fails, counted from one.</summary>
    public int? FailingCall { get; set; }

    public int Calls { get; private set; }

    /// <summary>Runs inside each call, with its number.</summary>
    public Func<int, Task>? During { get; set; }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (++Calls == FailingCall)
            throw new HttpRequestException("The model server went away.");

        if (During is not null)
            await During(Calls);

        List<string> texts = [.. values];
        Texts.AddRange(texts);

        return new GeneratedEmbeddings<Embedding<float>>(texts.Select(text => Of(text, dimensions)));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static Embedding<float> Of(string text, int dimensions)
    {
        int seed = text.Aggregate(17, (hash, c) => unchecked((hash * 31) + c));
#pragma warning disable CA5394 // The vectors have to repeat, and nothing here is a secret.
        Random random = new(seed);
        return new Embedding<float>(
            Enumerable.Range(0, dimensions).Select(_ => (random.NextSingle() * 2) - 1).ToArray());
#pragma warning restore CA5394
    }
}
