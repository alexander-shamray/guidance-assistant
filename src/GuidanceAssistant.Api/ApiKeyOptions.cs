namespace GuidanceAssistant.Api;

/// <summary>The callers the host knows, bound from <c>Auth</c>.</summary>
public sealed class ApiKeyOptions
{
    public const string Section = "Auth";

    public IList<ApiKey> ApiKeys { get; } = [];
}

public sealed class ApiKey
{
    public string Name { get; set; } = "";

    public string Key { get; set; } = "";
}
