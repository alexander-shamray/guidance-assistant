using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Evals.Recording;

/// <summary>Keeps a vector for each text, so that a changed passage costs one call and not a whole ingest.</summary>
/// <param name="inner">The model, which replay does without.</param>
/// <param name="model">Names whatever a vector depends on besides the text, so its size too.</param>
public sealed class RecordingEmbeddingGenerator(
    IEmbeddingGenerator<string, Embedding<float>>? inner,
    string model,
    RecordingStore store,
    RecordingMode mode) : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        List<(string Key, string Text)> wanted =
            [.. values.Select(text => (RequestKey.ForEmbedding(model, text), text))];
        List<(string Key, string Text)> missing =
            [.. wanted.Where(item => mode == RecordingMode.RecordAll || store.FindVector(item.Key) is null)];

        if (missing.Count > 0)
        {
            if (mode == RecordingMode.Replay || inner is null)
                throw new RecordingMissingException("embedding", missing[0].Key);

            GeneratedEmbeddings<Embedding<float>> vectors =
                await inner.GenerateAsync(missing.Select(item => item.Text), options, cancellationToken);
            foreach (((string key, _), Embedding<float> vector) in missing.Zip(vectors))
                store.AddVector(key, vector.Vector.ToArray());
        }

        return new GeneratedEmbeddings<Embedding<float>>(
            wanted.Select(item => new Embedding<float>(store.FindVector(item.Key)!)));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    /// <summary>Leaves the model to whoever made it.</summary>
    public void Dispose()
    {
    }
}
