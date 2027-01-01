using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Answering;

/// <summary>
/// Replies with the given texts in turn, and keeps what it was asked. A text that ends in <see cref="Cut"/> is a
/// reply stopped by the limit of tokens.
/// </summary>
internal sealed class ScriptedChatClient(params string[] replies) : IChatClient
{
    public const string Cut = "[cut]";

    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    public ChatClientMetadata? Metadata { get; init; } = new(defaultModelId: "configured-model");

    public ChatOptions? Options { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add([.. messages]);
        Options = options;

        string reply = replies[Requests.Count - 1];
        string text = reply.Replace(Cut, "", StringComparison.Ordinal);

        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            FinishReason = text.Length == reply.Length ? ChatFinishReason.Stop : ChatFinishReason.Length,
            ModelId = "scripted-model",
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10, TotalTokenCount = 110 },
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(ChatClientMetadata) ? Metadata : null;

    public void Dispose()
    {
    }
}
