namespace GuidanceAssistant.Core.Retrieval;

/// <param name="Distance">
/// From the question: 0 for the same direction, and larger for less alike. Null for a passage that was not found by
/// itself, and stands beside one that was or holds a sentence that was.
/// </param>
public sealed record RetrievedChunk(string DocumentId, string HeadingPath, string Text, double? Distance);
