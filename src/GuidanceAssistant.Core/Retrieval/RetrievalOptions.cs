using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Core.Retrieval;

public sealed class RetrievalOptions
{
    public const string Section = "Retrieval";

    [Range(1, 50)]
    public int TopK { get; set; } = 5;

    /// <summary>How far from the question a passage may be, from 0 for the same direction to 2 for the opposite.</summary>
    [Range(0.0, 2.0)]
    public double MaxDistance { get; set; } = 0.55;

    /// <summary>
    /// Goes before a question and never before a passage. This is the form Qwen3-Embedding was trained with; a
    /// model trained without one needs it empty.
    /// </summary>
    public string QueryPrefix { get; set; } =
        "Instruct: Given a question about UK tax, retrieve guidance passages that answer it\nQuery: ";
}
