using System.ClientModel;

namespace GuidanceAssistant.Infrastructure.Models;

internal static class ModelFailures
{
    private const int BadRequest = 400;

    /// <summary>
    /// Whether a failed call says something about the endpoint rather than about the request. A 400 is a request
    /// this service should not have sent, so it is left to surface as the defect it is.
    /// </summary>
    public static bool IsUnavailable(Exception failure) => failure switch
    {
        ClientResultException answered => answered.Status != BadRequest,
        HttpRequestException => true,

        // What the client throws after its last retry, with the failure of each attempt inside.
        AggregateException attempts => attempts.InnerExceptions.All(IsUnavailable),
        _ => false,
    };
}
