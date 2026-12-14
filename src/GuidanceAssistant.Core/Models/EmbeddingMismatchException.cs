namespace GuidanceAssistant.Core.Models;

/// <summary>The embedding endpoint answered, and not with what the configured model would give.</summary>
public sealed class EmbeddingMismatchException(string message) : ModelUnavailableException(message);
