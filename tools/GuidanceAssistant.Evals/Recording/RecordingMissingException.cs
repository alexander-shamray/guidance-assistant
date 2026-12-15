namespace GuidanceAssistant.Evals.Recording;

/// <summary>A request that no recording answers, which is what any change to a prompt or a passage makes.</summary>
public sealed class RecordingMissingException(string kind, string key) : Exception(
    $"There is no {kind} recording for request {key[..12]}. Something that goes into a request has changed. "
    + "Run `dotnet run --project tools/GuidanceAssistant.Evals -- record` beside the models, "
    + "and commit what it writes.");
