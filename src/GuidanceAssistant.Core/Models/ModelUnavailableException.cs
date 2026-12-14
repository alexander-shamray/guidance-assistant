namespace GuidanceAssistant.Core.Models;

/// <summary>A model did not answer, or not in a way that can be used. The message is fit for a caller.</summary>
public class ModelUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
