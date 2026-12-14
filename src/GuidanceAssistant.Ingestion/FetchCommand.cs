using System.Text.Json;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Infrastructure.GovUk;

namespace GuidanceAssistant.Ingestion;

public static class FetchCommand
{
    /// <summary>
    /// Replaces the corpus with the pages a file of paths lists. Nothing is written until every page has arrived.
    /// </summary>
    /// <returns>How many documents the corpus now holds.</returns>
    public static async Task<int> RunAsync(
        GovUkClient client,
        string sourcesFile,
        string corpusDirectory,
        CancellationToken ct)
    {
        string[] paths = JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(sourcesFile, ct))
            ?? throw new InvalidDataException($"{sourcesFile} holds no list of paths.");

        IReadOnlyList<CorpusDocument> documents = await client.FetchAsync(paths, ct);
        await CorpusWriter.WriteAsync(corpusDirectory, documents, ct);
        return documents.Count;
    }
}
