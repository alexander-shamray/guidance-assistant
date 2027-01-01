using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace GuidanceAssistant.Api;

public static class ApiKeyExtensions
{
    private const int ShortestKey = 16;

    /// <summary>Asks every endpoint for a known key unless it allows anonymous callers.</summary>
    public static IServiceCollection AddApiKeys(this IServiceCollection services)
    {
        services
            .AddOptions<ApiKeyOptions>()
            .BindConfiguration(ApiKeyOptions.Section)
            .Validate(
                options => options.ApiKeys.Count > 0 && options.ApiKeys.All(IsComplete),
                "Auth:ApiKeys needs at least one entry, each with a Name and a Key of visible ASCII characters.")
            .Validate(
                options => options.ApiKeys.DistinctBy(key => key.Key).Count() == options.ApiKeys.Count,
                "Auth:ApiKeys holds the same Key twice.")
            .Validate<IHostEnvironment>(
                (options, environment) =>
                    environment.IsDevelopment() || options.ApiKeys.All(key => key.Key?.Length >= ShortestKey),
                $"Auth:ApiKeys needs a Key of at least {ShortestKey} characters in each entry outside Development.")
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

    // A server trims a header's value, so a key that ends in a line break would never match.
    private static bool IsComplete(ApiKey key) =>
        !string.IsNullOrWhiteSpace(key.Name)
        && !string.IsNullOrEmpty(key.Key)
        && key.Key.All(c => c is > ' ' and <= '~');
}
