using System.Text.RegularExpressions;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Cuts blocks that are too long: a paragraph between sentences, a list between items, a table between rows.</summary>
internal static partial class MarkdownCutter
{
    private const int TableHeaderLines = 2;

    public static IEnumerable<MarkdownPiece> Cut(IReadOnlyList<string> blocks, int limit)
    {
        ListContext? list = null;
        string before = "";
        foreach (string block in blocks)
        {
            // A list with empty lines in it is several blocks, and one introduction serves them all.
            if (IsItem(block))
                list ??= new ListContext(Introduction(before), limit);
            else if (!IsInsideItem(block))
                list = null;

            before = block;

            IReadOnlyList<MarkdownPiece> pieces =
                list is not null ? list.Cut(block)
                : IsTable(block) ? CutTable(block, limit)
                : CutParagraph(block, limit);
            foreach (MarkdownPiece piece in pieces)
                yield return piece;
        }
    }

    /// <summary>
    /// As many whole sentences from a paragraph's end as fit a limit. Rows and items give none: without what stands
    /// above them they can say the opposite of what they said.
    /// </summary>
    public static string Tail(string block, int limit)
    {
        if (IsItem(block) || IsInsideItem(block) || IsTable(block))
            return "";

        string tail = "";
        foreach (string sentence in SentenceEnd().Split(block).Reverse())
        {
            string longer = tail.Length == 0 ? sentence : $"{sentence} {tail}";
            if (longer.Length > limit)
                break;

            tail = longer;
        }

        return tail;
    }

    /// <summary>
    /// A chunk's sentences, each to be searched for alone. A list and a table stay whole, a list with the sentence
    /// that introduces it, since an item or a row alone can say the opposite of what it says there.
    /// </summary>
    public static IEnumerable<string> Sentences(string chunk)
    {
        string before = "";
        string list = "";
        foreach (string block in chunk.Split(MarkdownPiece.BetweenBlocks))
        {
            // A list with empty lines in it is several blocks, and one introduction serves them all.
            if (IsItem(block) || IsInsideItem(block))
            {
                list = list.Length == 0
                    ? $"{Introduction(before)}{block}"
                    : $"{list}{MarkdownPiece.BetweenBlocks}{block}";
                before = block;
                continue;
            }

            if (list.Length > 0)
            {
                yield return list;
                list = "";
            }

            if (IsTable(block))
            {
                yield return $"{Introduction(before)}{block}";
            }
            else
            {
                foreach (string sentence in SentenceEnd().Split(block))
                    yield return sentence;
            }

            before = block;
        }

        if (list.Length > 0)
            yield return list;
    }

    private static bool IsItem(string text) => ListItem().IsMatch(text);

    // The second paragraph of an item is set in under the first.
    private static bool IsInsideItem(string text) => text.StartsWith(' ') && !IsItem(text);

    private static bool IsTable(string block) =>
        block.StartsWith('|') && block.Count(c => c == '\n') >= TableHeaderLines;

    private static bool IsRow(string line) => line.TrimStart(' ').StartsWith('|');

    private static bool StartsTable(ReadOnlySpan<string> lines) =>
        lines.Length > TableHeaderLines
        && IsRow(lines[0]) && Delimiter().IsMatch(lines[1]) && IsRow(lines[TableHeaderLines]);

    private static string Introduction(string before) =>
        before.EndsWith(':') ? $"{SentenceEnd().Split(before)[^1]}{MarkdownPiece.BetweenBlocks}" : "";

    private static IReadOnlyList<MarkdownPiece> CutParagraph(string block, int limit) =>
        block.Length <= limit
            ? [new MarkdownPiece(block, MarkdownPiece.BetweenBlocks, Header: "")]
            : [.. SentenceEnd()
                .Split(block)
                .SelectMany(sentence => CutBetweenWords(sentence, limit))
                .Select((part, index) => new MarkdownPiece(part, index == 0 ? MarkdownPiece.BetweenBlocks : " ", Header: ""))];

    // A row is never cut, so one longer than the limit makes a chunk longer than it.
    private static IReadOnlyList<MarkdownPiece> CutTable(string block, int limit)
    {
        if (block.Length <= limit)
            return [new MarkdownPiece(block, MarkdownPiece.BetweenBlocks, Header: "")];

        string[] lines = block.Split('\n');
        string header = $"{string.Join('\n', lines[..TableHeaderLines])}\n";

        return [.. lines[TableHeaderLines..].Select((row, index) => index == 0
            ? new MarkdownPiece($"{header}{row}", MarkdownPiece.BetweenBlocks, Header: "")
            : new MarkdownPiece(row, "\n", header))];
    }

    private static IEnumerable<string> CutBetweenWords(string text, int limit)
    {
        while (text.Length > limit)
        {
            int end = limit;
            while (end > 0 && !char.IsWhiteSpace(text[end]))
                end--;

            // Inside a word, and never between the two halves of one character.
            if (end == 0)
                end = limit > 1 && char.IsSurrogatePair(text[limit - 1], text[limit]) ? limit - 1 : limit;

            yield return text[..end];
            text = text[end..].TrimStart();
        }

        yield return text;
    }

    [GeneratedRegex(@"^ *(-|\d+\.) ")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"^ *\|[ :|-]*-[ :|-]*$")]
    private static partial Regex Delimiter();

    // Not before a small letter, which is what follows "e.g." and the like.
    [GeneratedRegex(@"(?<=[.!?])\s+(?![a-z])")]
    private static partial Regex SentenceEnd();

    /// <summary>
    /// Knows what stands above each item, which is what gives it its meaning: the sentence that introduces the list
    /// ("You cannot claim for:") and the items it is nested in ("cars, except:").
    /// </summary>
    private sealed class ListContext(string introduction, int limit)
    {
        private readonly Stack<(int Indent, string Text)> _above = [];

        public List<MarkdownPiece> Cut(string block)
        {
            List<MarkdownPiece> pieces = [];
            string[] lines = block.Split('\n');
            string table = "";
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index];
                int indent = line.Length - line.TrimStart(' ').Length;
                while ((IsItem(line) || IsInsideItem(line)) && _above.Count > 0 && _above.Peek().Indent >= indent)
                    _above.Pop();

                string header = $"{introduction}{string.Concat(_above.Reverse().Select(item => $"{item.Text}\n"))}";

                // What would fill more than half of every chunk is left out rather than repeated.
                if (header.Length > limit / 2)
                    header = "";

                if (StartsTable(lines.AsSpan(index)))
                {
                    table = $"{line}\n{lines[index + 1]}\n";

                    // The header rows stay with the first row under them where the three fit a chunk.
                    string first = $"{table}{lines[index + TableHeaderLines]}";
                    if (header.Length + first.Length <= limit)
                    {
                        line = first;
                        index += TableHeaderLines;
                    }
                    else
                    {
                        table = "";
                    }
                }
                else if (!IsRow(line))
                {
                    table = "";
                }
                else if (header.Length + table.Length + line.Length <= limit)
                {
                    header += table;
                }

                foreach (string part in CutBetweenWords(line, limit - header.Length))
                    pieces.Add(new MarkdownPiece(part, pieces.Count == 0 ? MarkdownPiece.BetweenBlocks : "\n", header));

                if (IsItem(line))
                    _above.Push((indent, line));
            }

            return pieces[0].Header.Length + block.Length <= limit ? [pieces[0] with { Text = block }] : pieces;
        }
    }
}
