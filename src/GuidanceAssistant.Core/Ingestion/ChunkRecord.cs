using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A chunk as the vector store holds it.</summary>
public sealed class ChunkRecord
{
    public string Id { get; set; } = "";

    public string DocumentId { get; set; } = "";

    public string HeadingPath { get; set; } = "";

    public string Text { get; set; } = "";

    public ReadOnlyMemory<float> Embedding { get; set; }

    /// <summary>Says what attributes cannot, because the size of a vector depends on the configured model.</summary>
    public static VectorStoreCollectionDefinition Definition(int dimensions) => new()
    {
        Properties =
        [
            new VectorStoreKeyProperty(nameof(Id), typeof(string)),
            new VectorStoreDataProperty(nameof(DocumentId), typeof(string)) { IsIndexed = true },
            new VectorStoreDataProperty(nameof(HeadingPath), typeof(string)),
            new VectorStoreDataProperty(nameof(Text), typeof(string)),
            new VectorStoreVectorProperty(nameof(Embedding), typeof(ReadOnlyMemory<float>), dimensions)
            {
                DistanceFunction = DistanceFunction.CosineDistance,
            },
        ],
    };

    /// <summary>One collection for each model, because vectors of two models cannot be compared.</summary>
    public static string CollectionName(string embeddingModel) =>
        $"chunks_{string.Concat(embeddingModel.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_'))}";
}
