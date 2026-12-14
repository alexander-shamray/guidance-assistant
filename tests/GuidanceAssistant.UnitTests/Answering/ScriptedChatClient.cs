using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Answering;

/// <summary>Replies with the given texts in turn, and keeps what it was asked.</summary>
internal sealed class ScriptedChatClient(params string[] replies) : IChatClient
{
    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    public ChatOptions? Options { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add([.. messages]);
        Options = options;

        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, replies[Requests.Count - 1]))
        {
            ModelId = "scripted-model",
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10, TotalTokenCount = 110 },
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata(defaultModelId: "configured-model") : null;

    public void Dispose()
    {
    }
}
