using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Core.Answering;

public sealed class AnswerOptions
{
    public const string Section = "Answer";

    /// <summary>The file in <c>prompts</c>, without its extension.</summary>
    [Required]
    public string PromptVersion { get; set; } = "answer.v1";

    /// <summary>For one reply. An answer with five quotations takes 400 to 900, and a longer one is cut off.</summary>
    [Range(1, 100_000)]
    public int MaxOutputTokens { get; set; } = 1200;
}
