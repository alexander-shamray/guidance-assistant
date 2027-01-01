using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.VectorData;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A chunk as the vector store holds it.</summary>
public sealed class ChunkRecord
{
    private const int LongestReadableName = 64;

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

    /// <summary>
    /// One collection for each model and size, because vectors of two models cannot be compared. The hash keeps
    /// apart the models whose names differ only in what a table's name cannot hold.
    /// </summary>
    public static string CollectionName(string embeddingModel, int dimensions) =>
        CollectionName("chunks", embeddingModel, dimensions);

    internal static string CollectionName(string content, string embeddingModel, int dimensions)
    {
        IEnumerable<char> readable = embeddingModel
            .Take(LongestReadableName)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(embeddingModel)))[..8];

        return string.Create(CultureInfo.InvariantCulture, $"{content}_{string.Concat(readable)}_{dimensions}_{hash}");
    }
}
