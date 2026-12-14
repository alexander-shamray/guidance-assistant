namespace GuidanceAssistant.Evals.Recording;

public enum RecordingMode
{
    /// <summary>Calls no model, and fails on a request that has no recording.</summary>
    Replay,

    /// <summary>Calls the model only for a request that has no recording.</summary>
    Record,

    /// <summary>Calls the model for every request, and replaces what was recorded.</summary>
    RecordAll,
}
