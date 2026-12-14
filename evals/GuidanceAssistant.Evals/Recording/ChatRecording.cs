namespace GuidanceAssistant.Evals.Recording;

/// <summary>A reply as it is kept in a file.</summary>
/// <param name="FinishReason">Kept because a reply that was cut off is asked for again in other words.</param>
public sealed record ChatRecording(
    string Text,
    string? Model,
    string? FinishReason,
    long? InputTokens,
    long? OutputTokens,
    long? TotalTokens,
    long ElapsedMilliseconds);
