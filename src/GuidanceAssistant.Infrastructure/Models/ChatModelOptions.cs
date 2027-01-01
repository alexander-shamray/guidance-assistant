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
    /// How many tokens the model's context holds, as it is served. It has no default, because no number is right for
    /// two models, and the service does not start when the longest prompt and its replies need more.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int ContextTokens { get; set; }

    /// <summary>
    /// How long one call may take. It is longer than a request to this service may, so that the request's own limit
    /// comes first and a slow model is not asked the same again for nothing.
    /// </summary>
    [Range(1, 86_400)]
    public int TimeoutSeconds { get; set; } = 600;
}
