using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace GuidanceAssistant.Api;

public static class ApiKeyExtensions
{
    /// <summary>Asks every endpoint for a known key unless it allows anonymous callers.</summary>
    public static IServiceCollection AddApiKeys(this IServiceCollection services)
    {
        services
            .AddOptions<ApiKeyOptions>()
            .BindConfiguration(ApiKeyOptions.Section)
            .Validate(
                options => options.ApiKeys.Count > 0 && options.ApiKeys.All(IsComplete),
                "Auth:ApiKeys needs at least one entry, each with a Name and a Key.")
            .ValidateOnStart();

        services
            .AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationHandler.SchemeName,
                configureOptions: null);

        services
            .AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    private static bool IsComplete(ApiKey key) =>
        !string.IsNullOrWhiteSpace(key.Name) && !string.IsNullOrWhiteSpace(key.Key);
}
