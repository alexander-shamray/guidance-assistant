using Microsoft.Extensions.AI;

namespace GuidanceAssistant.IntegrationTests.Asking;

/// <summary>Gives the same reply to every question, and none of them until it is let go.</summary>
internal sealed class HeldChatClient(string reply) : IChatClient
{
    private readonly SemaphoreSlim _asked = new(0);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends once one more question has reached the model.</summary>
    public Task AskedAsync(CancellationToken ct) => _asked.WaitAsync(ct);

    public void Release() => _released.TrySetResult();

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        _asked.Release();
        await _released.Task.WaitAsync(cancellationToken);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, reply));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() => _asked.Dispose();
}
