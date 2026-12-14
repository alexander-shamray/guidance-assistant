using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Infrastructure.Models;

/// <summary>An endpoint that speaks OpenAI's chat completions API, whoever serves it.</summary>
public sealed class ChatModelOptions
{
    public const string Section = "Models:Chat";

    [Required]
    public Uri? Endpoint { get; set; }

    [Required]
    public string ApiKey { get; set; } = "";

    [Required]
    public string Model { get; set; } = "";

    [Range(1, 100_000)]
    public int MaxOutputTokens { get; set; } = 600;
}
