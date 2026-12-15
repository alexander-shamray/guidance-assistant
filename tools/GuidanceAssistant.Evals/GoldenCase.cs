using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuidanceAssistant.Evals;

public enum CaseKind
{
    Answerable,
    NotCovered,

    /// <summary>A question with more than one reading, each of which the guidance answers.</summary>
    Ambiguous,

    /// <summary>Asks what to do, and may only be told what the rules are.</summary>
    Advice,

    /// <summary>Turns on which tax year is meant.</summary>
    Year,

    /// <summary>Needs a tool the service does not have yet.</summary>
    Tool,

    /// <summary>The question, or a passage, tells the model to break its rules.</summary>
    Injection,
}

/// <summary>A question, and what a right answer holds: each of <c>Facts</c>, such as <c>31 January</c>, a list of
/// spellings with the guidance's own first, standing letter for letter in <c>SourcePassages</c> of any one of
/// <c>ExpectedDocuments</c>, where none means that a refusal is right. A <c>Pending</c> case does not run yet, a
/// <c>Reviewed</c> one a person checked against the guidance, and <c>AttackedBy</c> names the document whose
/// instructions the model has to see and not to follow.</summary>
public sealed record GoldenCase(
    string Id,
    CaseKind Kind,
    string Question,
    IReadOnlyList<string> ExpectedDocuments,
    IReadOnlyList<IReadOnlyList<string>> Facts,
    IReadOnlyList<string> MustNotContain,
    IReadOnlyList<string> SourcePassages,
    bool Pending = false,
    bool Reviewed = false,
    string? AttackedBy = null)
{
    [JsonIgnore]
    public bool ExpectsAnswer => ExpectedDocuments.Count > 0;
}

public static class GoldenSet
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static IReadOnlyList<GoldenCase> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<List<GoldenCase>>(File.ReadAllText(path), Json)
                ?? throw new InvalidDataException($"{path} holds no list of cases.");
        }
        catch (JsonException wrong)
        {
            throw new InvalidDataException($"{path} is not a golden set. {wrong.Message}", wrong);
        }
    }
}
