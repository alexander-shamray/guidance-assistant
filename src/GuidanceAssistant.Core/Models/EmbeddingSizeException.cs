namespace GuidanceAssistant.Core.Models;

/// <summary>The embedding endpoint serves another model than the one configured.</summary>
public sealed class EmbeddingSizeException(int configured, int received) : Exception(
    $"The embedding endpoint returned a vector of {received} numbers, and Models:Embedding:Dimensions is {configured}.");
