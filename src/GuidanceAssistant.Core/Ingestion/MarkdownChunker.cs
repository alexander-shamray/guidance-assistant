using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>Cuts a document at its headings, and a section that is too long between its blocks.</summary>
public static partial class MarkdownChunker
{
    public static IReadOnlyList<GuidanceChunk> Split(CorpusDocument document, ChunkingOptions options)
    {
        Dictionary<string, int> seen = [];
        List<GuidanceChunk> chunks = [];
        foreach ((string path, List<string> blocks) in Sections(document))
        {
            foreach (string text in Pack(blocks, options))
            {
                string id = GuidanceChunk.IdOf(document.Entry.Id, path, text);
                int count = seen[id] = seen.GetValueOrDefault(id) + 1;
                chunks.Add(new GuidanceChunk(count == 1 ? id : $"{id}-{count}", document.Entry.Id, path, text));
            }
        }

        return chunks;
    }

    private static IEnumerable<(string Path, List<string> Blocks)> Sections(CorpusDocument document)
    {
        SortedDictionary<int, string> headings = [];
        List<string> blocks = [];
        foreach (string part in Blocks(document.Markdown))
        {
            if (Heading().Match(part) is not { Success: true } heading)
            {
                blocks.Add(part);
                continue;
            }

            yield return (Path(), blocks);

            blocks = [];
            int level = heading.Groups["level"].Length;
            foreach (int deeper in headings.Keys.Where(key => key >= level).ToList())
                headings.Remove(deeper);

            headings[level] = heading.Groups["text"].Value;
        }

        yield return (Path(), blocks);

        string Path() => string.Join(GuidanceChunk.HeadingSeparator, headings.Values.Prepend(document.Entry.Title));
    }

    private static IEnumerable<string> Pack(List<string> blocks, ChunkingOptions options)
    {
        string chunk = "";
        foreach (MarkdownPiece piece in MarkdownCutter.Cut(blocks, options.MaxCharacters))
        {
            string longer = $"{chunk}{piece.Glue}{piece.Text}";
            if (chunk.Length > 0 && longer.Length <= options.MaxCharacters)
            {
                chunk = longer;
                continue;
            }

            string overlap = "";
            if (chunk.Length > 0)
            {
                yield return chunk;

                // A header says what the piece needs above it, and the end of the last chunk would say it twice.
                if (piece.Header.Length == 0)
                    overlap = MarkdownCutter.Tail(Blocks(chunk)[^1], options.OverlapCharacters);
            }

            string start = $"{piece.Header}{piece.Text}";
            string overlapped = $"{overlap}{piece.Glue}{start}";
            chunk = overlap.Length > 0 && overlapped.Length <= options.MaxCharacters ? overlapped : start;
        }

        if (chunk.Length > 0)
            yield return chunk;
    }

    // Only line ends are trimmed: the spaces before a nested list's first item are what nests it.
    private static List<string> Blocks(string markdown) =>
    [
        .. markdown
            .Split(MarkdownPiece.BetweenBlocks)
            .Select(block => block.Trim('\n'))
            .Where(block => block.Length > 0),
    ];

    [GeneratedRegex("^(?<level>#{1,6}) (?<text>.+)$")]
    private static partial Regex Heading();
}
