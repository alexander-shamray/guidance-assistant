namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A passage small enough to search for and to cite.</summary>
/// <param name="Id">Made from the passage itself, so it stays the same when text around it changes.</param>
/// <param name="HeadingPath">The document's title and the headings above the passage.</param>
public sealed record GuidanceChunk(string Id, string DocumentId, string HeadingPath, string Text);
