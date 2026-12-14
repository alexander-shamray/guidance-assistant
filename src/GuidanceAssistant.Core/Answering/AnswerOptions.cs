using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Core.Answering;

public sealed class AnswerOptions
{
    public const string Section = "Answer";

    /// <summary>The file in <c>prompts</c>, without its extension.</summary>
    [Required]
    public string PromptVersion { get; set; } = "answer.v1";

    [Range(1, 100_000)]
    public int MaxOutputTokens { get; set; } = 600;
}
