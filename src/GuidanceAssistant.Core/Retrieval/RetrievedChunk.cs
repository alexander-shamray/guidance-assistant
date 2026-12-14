namespace GuidanceAssistant.Core.Retrieval;

/// <param name="Distance">From the question: 0 for the same direction, and larger for less alike.</param>
public sealed record RetrievedChunk(string DocumentId, string HeadingPath, string Text, double Distance);
