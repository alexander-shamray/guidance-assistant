using System.Globalization;
using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Core.Prompting;

/// <summary>A prompt read from a file whose name is its version.</summary>
public sealed partial class PromptTemplate
{
    private readonly string _system;
    private readonly string _user;
    private readonly string _repair;

    private PromptTemplate(string version, string text)
    {
        Version = version;
        _system = Section(text, "system", "today", "taxYear");
        _user = Section(text, "user", "documents", "question");
        _repair = Section(text, "repair", "errors");
    }

    public string Version { get; }

    /// <summary>Reads <c>{version}.md</c>, refusing one that lacks a section or a placeholder.</summary>
    public static PromptTemplate Load(string directory, string version) =>
        new(version, File.ReadAllText(Path.Combine(directory, $"{version}.md")).ReplaceLineEndings("\n"));

    public IReadOnlyList<ChatMessage> Render(string question, IReadOnlyList<RetrievedChunk> chunks, DateOnly asOf) =>
    [
        new(ChatRole.System, Fill(_system, new()
        {
            ["today"] = asOf.ToString("d MMMM yyyy", CultureInfo.InvariantCulture),
            ["taxYear"] = UkTaxYear.For(asOf),
        })),
        new(ChatRole.User, Fill(_user, new()
        {
            ["documents"] = string.Join('\n', chunks.Select(Wrap)),
            ["question"] = WithoutTags(question),
        })),
    ];

    /// <summary>Asks for the reply before it again, with what was wrong.</summary>
    public ChatMessage RenderRepair(IReadOnlyList<string> errors) =>
        new(ChatRole.User, Fill(_repair, new() { ["errors"] = string.Join('\n', errors.Select(e => $"- {e}")) }));

    private static string Wrap(RetrievedChunk chunk)
    {
        string heading = WithoutTags(chunk.HeadingPath).Replace('"', '\'');
        return $"<document id=\"{chunk.DocumentId}\" heading=\"{heading}\">\n{WithoutTags(chunk.Text)}\n</document>";
    }

    /// <summary>Breaks what would read as the start or the end of a document.</summary>
    private static string WithoutTags(string text) => DocumentTag().Replace(text, "< ");

    /// <summary>One pass over the template, so that a placeholder inside an inserted text stays text.</summary>
    private static string Fill(string template, Dictionary<string, string> values) =>
        Placeholder().Replace(template, match => values[match.Groups["name"].Value]);

    private static string Section(string text, string name, params string[] placeholders)
    {
        Match section = Regex.Match(text, $@"^# {name}\n(?<body>.*?)(?=^# |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        if (!section.Success)
            throw new InvalidDataException($"The prompt has no section '# {name}'.");

        string body = section.Groups["body"].Value.Trim();
        HashSet<string> present = [.. Placeholder().Matches(body).Select(match => match.Groups["name"].Value)];
        if (placeholders.Except(present).FirstOrDefault() is { } missing)
            throw new InvalidDataException($"The prompt's section '# {name}' has no {{{{{missing}}}}}.");

        if (present.Except(placeholders).FirstOrDefault() is { } unknown)
            throw new InvalidDataException($"Nothing fills {{{{{unknown}}}}} in the prompt's section '# {name}'.");

        return body;
    }

    [GeneratedRegex(@"\{\{(?<name>\w+)\}\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"<(?=\s*/?\s*document)", RegexOptions.IgnoreCase)]
    private static partial Regex DocumentTag();
}
