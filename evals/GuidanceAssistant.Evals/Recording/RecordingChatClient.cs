using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Evals.Recording;

/// <summary>Stands between the code and a model, and answers from a recording where it can.</summary>
/// <param name="inner">The model, which replay does without.</param>
/// <param name="kind">What the replies are for: <c>chat</c> or <c>judge</c>.</param>
public sealed class RecordingChatClient(
    IChatClient? inner,
    string kind,
    string model,
    RecordingStore store,
    RecordingMode mode) : IChatClient
{
    /// <summary>How long the model took for all the replies so far, whether they were recorded now or before.</summary>
    public TimeSpan ModelTime { get; private set; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        List<ChatMessage> request = [.. messages];
        string key = RequestKey.ForChat(kind, model, request, options);
        if (mode != RecordingMode.RecordAll && store.FindReply(kind, key) is { } recorded)
            return Response(recorded);

        if (mode == RecordingMode.Replay || inner is null)
            throw new RecordingMissingException(kind, key);

        long started = Stopwatch.GetTimestamp();
        ChatResponse response = await inner.GetResponseAsync(request, options, cancellationToken);
        ChatRecording reply = new(
            response.Text,
            response.ModelId,
            response.FinishReason?.Value,
            response.Usage?.InputTokenCount,
            response.Usage?.OutputTokenCount,
            response.Usage?.TotalTokenCount,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        store.Add(kind, key, reply);

        // What was recorded, and not what came, so that the run that records scores what replay will score.
        return Response(reply);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Nothing that is evaluated streams its reply.");

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata(defaultModelId: model) : null;

    /// <summary>Leaves the model to whoever made it.</summary>
    public void Dispose()
    {
    }

    private ChatResponse Response(ChatRecording reply)
    {
        ModelTime += TimeSpan.FromMilliseconds(reply.ElapsedMilliseconds);

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, reply.Text))
        {
            ModelId = reply.Model,
            FinishReason = reply.FinishReason is null ? null : new ChatFinishReason(reply.FinishReason),
            Usage = new UsageDetails
            {
                InputTokenCount = reply.InputTokens,
                OutputTokenCount = reply.OutputTokens,
                TotalTokenCount = reply.TotalTokens,
            },
        };
    }
}
