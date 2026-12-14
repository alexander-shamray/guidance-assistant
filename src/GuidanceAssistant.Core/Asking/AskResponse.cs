using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.Core.Asking;

public enum AskStatus
{
    Answered,
    NotCovered,
    ModelUnavailable,
}

/// <param name="Passages">Filled only when the model was not available and the passages are all there is.</param>
/// <param name="FollowUp">An offer to pass the question to a person, or null when there is none.</param>
public sealed record AskResponse(
    AskStatus Status,
    string Answer,
    Confidence Confidence,
    IReadOnlyList<AskCitation> Citations,
    IReadOnlyList<AskPassage> Passages,
    AskFollowUp? FollowUp,
    AskMeta Meta)
{
    public const string NotCoveredText = "This is not covered by the guidance I have.";
}

/// <summary>The title and the link come from the corpus, never from the model.</summary>
public sealed record AskCitation(string DocumentId, string Title, Uri SourceUrl, string Quote);

public sealed record AskPassage(string DocumentId, string Title, Uri SourceUrl, string Text);

public sealed record AskFollowUp(Guid Id, string Question, DateTimeOffset ExpiresAt);

/// <summary>What an answer has to be traced back to.</summary>
/// <param name="AsOf">The date in London the answer was given for.</param>
public sealed record AskMeta(string PromptVersion, string Model, string CorpusVersion, DateOnly AsOf);
