using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Infrastructure.Models;

/// <summary>An endpoint that speaks OpenAI's embeddings API, whoever serves it.</summary>
public sealed class EmbeddingModelOptions
{
    public const string Section = "Models:Embedding";

    [Required]
    public Uri? Endpoint { get; set; }

    [Required]
    public string ApiKey { get; set; } = "";

    [Required]
    public string Model { get; set; } = "";

    /// <summary>SQL Server stores a vector of at most 1,998 numbers of single precision.</summary>
    [Range(1, 1998)]
    public int Dimensions { get; set; } = 1024;

    /// <summary>How long one call may take. Ingestion sends several passages in one.</summary>
    [Range(1, 86_400)]
    public int TimeoutSeconds { get; set; } = 600;
}
