using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A sentence as the vector store holds it. Its text is in the corpus.</summary>
public sealed class SentenceRecord
{
    public string Id { get; set; } = "";

    public string PassageId { get; set; } = "";

    public ReadOnlyMemory<float> Embedding { get; set; }

    public static VectorStoreCollectionDefinition Definition(int dimensions) => new()
    {
        Properties =
        [
            new VectorStoreKeyProperty(nameof(Id), typeof(string)),
            new VectorStoreDataProperty(nameof(PassageId), typeof(string)),
            new VectorStoreVectorProperty(nameof(Embedding), typeof(ReadOnlyMemory<float>), dimensions)
            {
                DistanceFunction = DistanceFunction.CosineDistance,
            },
        ],
    };

    public static string CollectionName(string embeddingModel, int dimensions) =>
        ChunkRecord.CollectionName("sentences", embeddingModel, dimensions);
}
