using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Core.Answering;

public enum AnswerKind
{
    Answered,
    NotCovered,

    /// <summary>Two replies failed the checks, and there is nothing to show.</summary>
    Invalid,
}

/// <summary>Why a reply was not accepted.</summary>
public enum ReplyFault
{
    /// <summary>The limit of tokens stopped it.</summary>
    CutOff,
    NotJson,

    /// <summary>What <see cref="AnswerValidator"/> found.</summary>
    FailedCheck,
}

/// <summary>An answer, and what evaluation needs to know of how it came about.</summary>
/// <param name="Final">The reply that passed, and null when none did or the model was not called.</param>
/// <param name="First">The first reply, and null when it was not JSON or the model was not called.</param>
/// <param name="Faults">One for each reply that was not accepted, in order.</param>
/// <param name="Usage">The tokens of both calls.</param>
public sealed record AnswerOutcome(
    AnswerKind Kind,
    ModelAnswer? Final,
    ModelAnswer? First,
    IReadOnlyList<string> FirstErrors,
    IReadOnlyList<ReplyFault> Faults,
    IReadOnlyList<RetrievedChunk> Retrieved,
    UsageDetails Usage,
    string Model);
