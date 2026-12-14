namespace GuidanceAssistant.Core.Ingestion;

/// <summary>
/// Sizes in characters, at about four to a token, so that cutting the corpus depends on no model's tokenizer.
/// </summary>
public sealed record ChunkingOptions(int MaxCharacters = 1600, int OverlapCharacters = 240);
