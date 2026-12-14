namespace GuidanceAssistant.Evals.Recording;

/// <summary>A reply as it is kept in a file.</summary>
/// <param name="Request">What <see cref="RequestKey"/> made of the request.</param>
/// <param name="Model">The name the model gave, which need not be the one that was asked for.</param>
/// <param name="FinishReason">Kept because a reply that was cut off is asked for again in other words.</param>
public sealed record ChatRecording(
    string Request,
    string Text,
    string? Model,
    string? FinishReason,
    long? InputTokens,
    long? OutputTokens,
    long? TotalTokens,
    long ElapsedMilliseconds);
