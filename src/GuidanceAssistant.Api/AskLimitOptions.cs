using System.ComponentModel.DataAnnotations;

namespace GuidanceAssistant.Api;

/// <summary>How much may be asked. Each copy of the service counts alone, and anew when it starts.</summary>
public sealed class AskLimitOptions
{
    public const string Section = "Limits";

    /// <summary>For one caller. At 12 seconds a reply, six keep little more than one place busy.</summary>
    [Range(1, 100_000)]
    public int RequestsPerMinute { get; set; } = 6;

    /// <summary>
    /// For all callers together. One of them may hold all places but one, or the only one there is. It belongs to the
    /// model server: set it to what that answers side by side. Three replies of 12 seconds end inside the minute a
    /// request has even where the server gives them one after the other.
    /// </summary>
    [Range(1, 10_000)]
    public int MaxConcurrent { get; set; } = 3;
}
