using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Common.Application;
using Common.Web;
using FluentValidation;
using GuidanceAssistant.Core.Asking;

namespace GuidanceAssistant.Api;

public static class AskEndpoint
{
    public static IServiceCollection AddAsking(this IServiceCollection services)
    {
        services.AddDispatcher();
        services.AddPluggableFrom(typeof(AskHandler).Assembly);
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddSingleton<IValidator<AskQuery>, AskQueryValidator>();
        services.AddHealthChecks().AddCheck<CorpusReadinessCheck>("corpus", tags: ["ready"]);
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

        return services;
    }

    public static void MapAsk(this IEndpointRouteBuilder app) =>
        app.MapPost(
            "/api/ask",
            async (
                AskQuery query,
                ClaimsPrincipal caller,
                IDispatcher dispatcher,
                ILogger<Program> logger,
                CancellationToken ct) =>
            {
                // On every line below, the ones that say what a model's reply spent among them.
                using IDisposable? scope = logger.BeginScope(
                    new Dictionary<string, object> { ["Caller"] = caller.Identity?.Name ?? "" });

                Result<AskResponse> result = await dispatcher.QueryAsync(query, ct);

                // Blueprint's table has no 502, and this service is the gateway whose upstream answered badly.
                return result.IsFailure && result.Error == AskErrors.InvalidAnswer
                    ? Results.Problem(
                        detail: result.Error.Description,
                        statusCode: StatusCodes.Status502BadGateway,
                        extensions: new Dictionary<string, object?> { ["code"] = result.Error.Code })
                    : result.ToHttpResult();
            }).RequireAskLimits();
}
