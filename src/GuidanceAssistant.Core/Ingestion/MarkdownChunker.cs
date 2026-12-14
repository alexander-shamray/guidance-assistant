using System.Security.Cryptography;
using System.Text;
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
                string id = $"{document.Entry.Id}#{Hash($"{path}\n{text}")}";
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

        string Path() => string.Join(" > ", headings.Values.Prepend(document.Entry.Title));
    }

    private static IEnumerable<string> Pack(List<string> blocks, ChunkingOptions options)
    {
        string chunk = "";
        IEnumerable<MarkdownBlock> parsed =
            blocks.Select((text, index) => MarkdownBlock.Parse(text, before: index == 0 ? "" : blocks[index - 1]));
        foreach (MarkdownPiece piece in parsed.SelectMany(block => block.Pieces(options.MaxCharacters)))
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
                overlap = MarkdownBlock.Parse(Blocks(chunk)[^1], before: "").Tail(options.OverlapCharacters);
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

    private static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];

    [GeneratedRegex("^(?<level>#{1,6}) (?<text>.+)$")]
    private static partial Regex Heading();
}
