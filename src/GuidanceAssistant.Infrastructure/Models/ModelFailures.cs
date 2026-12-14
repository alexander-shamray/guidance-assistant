using System.ClientModel;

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
    /// Whether a failed call is the endpoint's doing: it was not reached, it refused, or its reply could not be read,
    /// for which the client throws whatever its parser met, or it took longer than the client waits. A 400 is a request this service should not have sent, so
    /// it is left to surface as the defect it is.
    /// </summary>
    public static bool IsUnavailable(Exception failure, CancellationToken ct) => failure switch
    {
        ClientResultException answered => answered.Status != BadRequest,
        OperationCanceledException => !ct.IsCancellationRequested,

        // What the client throws after its last retry, with the failure of each attempt inside.
        AggregateException attempts => attempts.InnerExceptions.All(attempt => IsUnavailable(attempt, ct)),
        _ => true,
    };
}
