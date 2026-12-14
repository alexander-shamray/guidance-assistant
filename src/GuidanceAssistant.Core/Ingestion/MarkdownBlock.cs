using System.Text.RegularExpressions;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A paragraph, a list or a table, as the parts it may be cut between.</summary>
/// <param name="Header">What each piece of a cut table starts with, and empty for the other two.</param>
internal sealed partial record MarkdownBlock(IReadOnlyList<string> Parts, string Separator, string Header)
{
    private const int HeaderLines = 2;

    private string Text => $"{Header}{string.Join(Separator, Parts)}";

    private bool IsTable => Header.Length > 0;

    public static MarkdownBlock Parse(string text)
    {
        string[] lines = text.Split('\n');
        if (text.StartsWith('|') && lines.Length > HeaderLines)
        {
            string header = $"{string.Join('\n', lines[..HeaderLines])}\n";
            return new MarkdownBlock(lines[HeaderLines..], "\n", header);
        }

        return ListItem().IsMatch(text)
            ? new MarkdownBlock(lines, "\n", Header: "")
            : new MarkdownBlock(SentenceEnd().Split(text), " ", Header: "");
    }

    /// <summary>The whole block when it fits a limit, and otherwise its parts, cut between words if need be.</summary>
    public IReadOnlyList<MarkdownPiece> Pieces(int limit)
    {
        if (Text.Length <= limit)
            return [new MarkdownPiece(Text, MarkdownPiece.BetweenBlocks, Header: "")];

        IEnumerable<string> parts = IsTable ? Parts : Parts.SelectMany(part => CutBetweenWords(part, limit));

        return [.. parts.Select((part, index) => index == 0
            ? new MarkdownPiece($"{Header}{part}", MarkdownPiece.BetweenBlocks, Header: "")
            : new MarkdownPiece(part, Separator, Header))];
    }

    /// <summary>As many whole parts from the end as fit a limit. A table gives none, since it repeats its header.</summary>
    public string Tail(int limit)
    {
        if (IsTable)
            return "";

        string tail = "";
        foreach (string part in Parts.Reverse())
        {
            string longer = tail.Length == 0 ? part : $"{part}{Separator}{tail}";
            if (longer.Length > limit)
                break;

            tail = longer;
        }

        return tail;
    }

    private static IEnumerable<string> CutBetweenWords(string text, int limit)
    {
        while (text.Length > limit)
        {
            int space = text.LastIndexOf(' ', limit);
            int end = space > 0 ? space : limit;
            yield return text[..end];
            text = text[end..].TrimStart();
        }

        yield return text;
    }

    [GeneratedRegex(@"^ *(-|\d+\.) ")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();
}

/// <summary>What a chunk is put together from.</summary>
/// <param name="Glue">What stands between it and the piece before it in the same chunk.</param>
/// <param name="Header">What it needs above it when it is the first of a chunk.</param>
internal sealed record MarkdownPiece(string Text, string Glue, string Header)
{
    public const string BetweenBlocks = "\n\n";
}
