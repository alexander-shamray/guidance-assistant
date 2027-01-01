using System.ClientModel;
using System.Text.Json;

namespace GuidanceAssistant.Infrastructure.Models;

internal static class ModelFailures
{
    private const int BadRequest = 400;

    /// <summary>
    /// Whether the caller stopped waiting, but the client says so in other words: when a retry is cancelled, it
    /// throws the failures of all attempts together.
    /// </summary>
    public static bool IsCancelled(Exception failure, CancellationToken ct) =>
        ct.IsCancellationRequested && failure is not OperationCanceledException;

    /// <summary>
    /// Whether a failed call is the endpoint's doing: it was not reached, it refused, its reply could not be read, for
    /// which the client throws whatever its parser met, or it took longer than the client waits. A 400 surfaces as the
    /// defect of this service that it is, but for the one <see cref="IsPromptTooLong"/> knows.
    /// </summary>
    public static bool IsUnavailable(Exception failure, CancellationToken ct) => failure switch
    {
        ClientResultException answered => answered.Status != BadRequest,
        OperationCanceledException => !ct.IsCancellationRequested,

        // What the client throws after its last retry, with the failure of each attempt inside.
        AggregateException attempts => attempts.InnerExceptions.All(attempt => IsUnavailable(attempt, ct)),
        _ => true,
    };

    /// <summary>Whether the endpoint refused a prompt because the model's context cannot hold it.</summary>
    public static bool IsPromptTooLong(Exception failure)
    {
        if (failure is not ClientResultException { Status: BadRequest } refusal
            || refusal.GetRawResponse() is not { } response)
        {
            return false;
        }

        try
        {
            using JsonDocument body = JsonDocument.Parse(response.Content);
            return body.RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("error", out JsonElement error)
                && error.ValueKind == JsonValueKind.Object
                && (Is(error, "code", "context_length_exceeded") || Is(error, "type", "exceed_context_size_error"));
        }
        catch (JsonException)
        {
            return false;
        }

        static bool Is(JsonElement error, string name, string value) =>
            error.TryGetProperty(name, out JsonElement held)
            && held.ValueKind == JsonValueKind.String
            && held.ValueEquals(value);
    }
}
