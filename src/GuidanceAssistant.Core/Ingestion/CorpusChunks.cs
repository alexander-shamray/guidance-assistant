using System.Security.Cryptography;
using System.Text;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A corpus cut into chunks, and the version of that cut.</summary>
/// <param name="Version">
/// Made from the chunks' ids. A collection filled from another text, under another title or with other sizes has
/// another version, even where the corpus has the same one.
/// </param>
public sealed record CorpusChunks(IReadOnlyList<GuidanceChunk> Chunks, string Version)
{
    public static CorpusChunks Of(GuidanceCorpus corpus) => Of(corpus, new ChunkingOptions());

    public static CorpusChunks Of(GuidanceCorpus corpus, ChunkingOptions options)
    {
        List<GuidanceChunk> chunks =
            [.. corpus.Documents.SelectMany(document => MarkdownChunker.Split(document, options))];
        byte[] ids = Encoding.UTF8.GetBytes(string.Join('\n', chunks.Select(chunk => chunk.Id)));

        return new CorpusChunks(chunks, Convert.ToHexStringLower(SHA256.HashData(ids))[..12]);
    }
}
