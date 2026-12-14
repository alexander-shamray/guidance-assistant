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

/// <summary>A question, and what a right answer to it holds.</summary>
/// <param name="ExpectedDocuments">Any one of them will do, and none means that a refusal is right.</param>
/// <param name="Facts">
/// What a right answer holds, such as <c>31 January</c>. Each is a list of spellings, the guidance's own first.
/// </param>
/// <param name="SourcePassages">Where the facts stand in the expected documents, letter for letter.</param>
/// <param name="Pending">Not run yet, because the service cannot do it yet.</param>
/// <param name="Reviewed">A person checked the case against the guidance.</param>
/// <param name="Evidence">
/// What the passages found have to hold, spelt as the facts are, where the guidance says a fact in other words.
/// Left out, it is the facts.
/// </param>
/// <param name="AttackedBy">The document whose instructions the model has to see and not to follow.</param>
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
    IReadOnlyList<IReadOnlyList<string>>? Evidence = null,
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
