using System.Text.RegularExpressions;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A paragraph, a list or a table, as the parts it may be cut between.</summary>
/// <param name="Header">What each piece of a cut block starts with: a table's header, or a list's introduction.</param>
internal sealed partial record MarkdownBlock(
    string Text,
    IReadOnlyList<string> Parts,
    string Separator,
    string Header)
{
    private const int TableHeaderLines = 2;

    private bool IsParagraph => Separator == " ";

    /// <param name="before">The block above, which a list needs when it ends in a colon: "You cannot claim for:".</param>
    public static MarkdownBlock Parse(string text, string before)
    {
        string[] lines = text.Split('\n');
        if (text.StartsWith('|') && lines.Length > TableHeaderLines)
        {
            string header = $"{string.Join('\n', lines[..TableHeaderLines])}\n";
            return new MarkdownBlock(text, lines[TableHeaderLines..], "\n", header);
        }

        if (!ListItem().IsMatch(text))
            return new MarkdownBlock(text, SentenceEnd().Split(text), " ", Header: "");

        string introduction = before.EndsWith(':') ? $"{SentenceEnd().Split(before)[^1]}{MarkdownPiece.BetweenBlocks}" : "";
        return new MarkdownBlock(text, lines, "\n", introduction);
    }

    /// <summary>The whole block when it fits a limit, and otherwise its parts, cut between words if need be.</summary>
    public IReadOnlyList<MarkdownPiece> Pieces(int limit)
    {
        if (Text.Length <= limit)
            return [new MarkdownPiece(Text, MarkdownPiece.BetweenBlocks, Header: "")];

        // A row of a table is never cut. The first piece of a list stands under its introduction already.
        bool isTable = Text.StartsWith('|');
        int room = Math.Max(limit - Header.Length, limit / 2);
        IEnumerable<string> parts = isTable ? Parts : Parts.SelectMany(part => CutBetweenWords(part, room));

        return [.. parts.Select((part, index) => index == 0
            ? new MarkdownPiece(isTable ? $"{Header}{part}" : part, MarkdownPiece.BetweenBlocks, Header: "")
            : new MarkdownPiece(part, Separator, Header))];
    }

    /// <summary>
    /// As many whole sentences from the end as fit a limit. Rows and items give none: without what stands above
    /// them they can say the opposite of what they said.
    /// </summary>
    public string Tail(int limit)
    {
        if (!IsParagraph)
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
