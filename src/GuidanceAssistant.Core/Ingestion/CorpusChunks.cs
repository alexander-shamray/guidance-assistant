using System.Security.Cryptography;
using System.Text;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A corpus cut into chunks, and the version of that cut.</summary>
/// <param name="Version">
/// Made from the ids of the chunks and of their sentences. A collection filled from another text, under another title
/// or with other sizes has another version, even where the corpus has the same one.
/// </param>
public sealed record CorpusChunks(IReadOnlyList<GuidanceChunk> Chunks, string Version)
{
    public IReadOnlyList<PassageSentence> Sentences { get; } = [.. Chunks.SelectMany(PassageSentence.Of)];

    public static CorpusChunks Of(GuidanceCorpus corpus) => Of(corpus, new ChunkingOptions());

    public static CorpusChunks Of(GuidanceCorpus corpus, ChunkingOptions options)
    {
        CorpusChunks cut = new(
            [.. corpus.Documents.SelectMany(document => MarkdownChunker.Split(document, options))],
            Version: "");
        byte[] ids = Encoding.UTF8.GetBytes(string.Join(
            '\n',
            cut.Chunks.Select(chunk => chunk.Id).Concat(cut.Sentences.Select(sentence => sentence.Id))));

        return cut with { Version = Convert.ToHexStringLower(SHA256.HashData(ids))[..12] };
    }

    public GuidanceChunk? Passage(string id) => Chunks.FirstOrDefault(chunk => chunk.Id == id);

    /// <summary>The chunk before one and the chunk after it, where each is short and under the same heading.</summary>
    /// <param name="longest">In characters.</param>
    public IEnumerable<GuidanceChunk> Beside(string id, int longest)
    {
        for (int index = 0; index < Chunks.Count; index++)
        {
            if (Chunks[index].Id == id)
            {
                GuidanceChunk found = Chunks[index];
                return Chunks
                    .Take(Math.Max(0, index - 1)..(index + 2))
                    .Where(chunk => chunk.Id != id
                        && chunk.DocumentId == found.DocumentId
                        && chunk.HeadingsAbove == found.HeadingsAbove
                        && chunk.Text.Length <= longest);
            }
        }

        return [];
    }
}
