using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Core.Retrieval;

public sealed class RetrievalOptions
{
    public const string Section = "Retrieval";

    [Range(1, 50)]
    public int TopK { get; set; } = 5;

    /// <summary>
    /// How long a section beside a found one may be, in characters, to come along with it. Guidance cuts one rule into
    /// short sections, such as a deadline for paper and one for online returns, and a question is near to one of them.
    /// With 0 none comes along.
    /// </summary>
    [Range(0, 5000)]
    public int NeighbourLength { get; set; } = 300;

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
