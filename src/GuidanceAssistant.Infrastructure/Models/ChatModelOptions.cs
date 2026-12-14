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

    /// <summary>
    /// How long one call may take. It is longer than a request to this service may, so that the request's own limit
    /// comes first and a slow model is not asked the same again for nothing.
    /// </summary>
    [Range(1, 86_400)]
    public int TimeoutSeconds { get; set; } = 600;
}
