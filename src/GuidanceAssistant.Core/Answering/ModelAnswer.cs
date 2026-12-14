using System.ComponentModel;

namespace GuidanceAssistant.Core.Answering;

public enum Confidence
{
    High,
    Medium,
    Low,
    None,
}

/// <summary>What the model is asked to reply with. Its JSON schema goes with the request.</summary>
public sealed record ModelAnswer(
    [property: Description("Whether the passages answer the question.")] bool Covered,
    [property: Description("The answer in plain English, or an empty string.")] string Answer,
    Confidence Confidence,
    IReadOnlyList<ModelCitation> Citations);

public sealed record ModelCitation(
    [property: Description("The id of the passage.")] string DocumentId,
    [property: Description("Text copied letter for letter from that passage.")] string Quote);
