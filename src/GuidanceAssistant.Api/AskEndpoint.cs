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
        app.MapPost("/api/ask", async (AskQuery query, IDispatcher dispatcher, CancellationToken ct) =>
        {
            Result<AskResponse> result = await dispatcher.QueryAsync(query, ct);

            // Blueprint's table has no 502, and this service is the gateway whose upstream answered badly.
            return result.IsFailure && result.Error == AskErrors.InvalidAnswer
                ? Results.Problem(
                    detail: result.Error.Description,
                    statusCode: StatusCodes.Status502BadGateway,
                    extensions: new Dictionary<string, object?> { ["code"] = result.Error.Code })
                : result.ToHttpResult();
        });
}
