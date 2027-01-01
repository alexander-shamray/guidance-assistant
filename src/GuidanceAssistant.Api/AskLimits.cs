using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.Api;

/// <summary>Keeps one caller, and all of them together, from spending the models without bound.</summary>
public static class AskLimits
{
    /// <summary>In bytes. A question of 1,000 characters takes 6,000 when every one of them is escaped.</summary>
    private const int LargestBody = 8 * 1024;

    private const string Policy = "ask";

    // Nothing says when a place comes free, and a reply takes some ten seconds.
    private const int BusyRetrySeconds = 5;

    public static IServiceCollection AddAskLimits(this IServiceCollection services)
    {
        services
            .AddOptions<AskLimitOptions>()
            .BindConfiguration(AskLimitOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<AskLimitOptions>>((limiter, limits) =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = RefuseAsync;

            // The middleware takes this one first, so a refusal for want of a place costs a caller none of its own.
            // One caller never holds the last place, unless there is only one.
            int all = limits.Value.MaxConcurrent;
            limiter.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                AtOnce(Math.Max(1, all - 1), CallerOf),
                AtOnce(all, _ => ""));

            limiter.AddPolicy(
                Policy,
                context => RateLimitPartition.GetFixedWindowLimiter(
                    CallerOf(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.Value.RequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                    }));
        });

        return services;
    }

    /// <summary>Puts the limits on an endpoint. They hold once the caller is known.</summary>
    public static void RequireAskLimits(this IEndpointConventionBuilder endpoint) =>
        endpoint.RequireRateLimiting(Policy).WithMetadata(new RequestSizeLimitAttribute(LargestBody));

    // The key says whether the limit applies, so that no caller's name can be the key of what has none.
    private static PartitionedRateLimiter<HttpContext> AtOnce(int places, Func<HttpContext, string> sharedBy) =>
        PartitionedRateLimiter.Create<HttpContext, (bool Limited, string SharedBy)>(context => IsLimited(context)
            ? RateLimitPartition.GetConcurrencyLimiter(
                (true, sharedBy(context)),
                _ => new ConcurrencyLimiterOptions { PermitLimit = places })
            : RateLimitPartition.GetNoLimiter((false, "")));

    private static string CallerOf(HttpContext context) => context.User.Identity?.Name ?? "";

    private static bool IsLimited(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == Policy;

    private static async ValueTask RefuseAsync(OnRejectedContext refused, CancellationToken ct)
    {
        // Only the limit of one caller knows when it ends.
        bool overLimit = refused.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan wait);
        int seconds = overLimit ? Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) : BusyRetrySeconds;
        HttpContext context = refused.HttpContext;
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        // Try, so a caller that accepts no problem body still gets the status and the header.
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Detail = overLimit
                    ? "This caller has asked as many questions as it may in a minute."
                    : "As many questions are being answered at once as the service allows, for this caller or for all.",
                Extensions = { ["code"] = overLimit ? "caller.overLimit" : "service.busy" },
            },
        });
    }
}
