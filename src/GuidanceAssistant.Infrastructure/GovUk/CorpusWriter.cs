using System.Text.Json;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Infrastructure.GovUk;

public static class CorpusWriter
{
    /// <summary>Makes a directory hold exactly these documents.</summary>
    public static async Task WriteAsync(
        string directory,
        IReadOnlyList<CorpusDocument> documents,
        CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        foreach (string file in Directory.EnumerateFiles(directory, "*.md").ToList())
            File.Delete(file);

        foreach (CorpusDocument document in documents)
        {
            string file = Path.Combine(directory, GuidanceCorpus.FileNameOf(document.Entry.Id));
            await File.WriteAllTextAsync(file, document.Markdown, ct);
        }

        IEnumerable<ManifestEntry> entries = documents
            .Select(document => document.Entry)
            .OrderBy(entry => entry.Id, StringComparer.Ordinal);
        string manifest = JsonSerializer.Serialize(entries, GuidanceCorpus.ManifestJson);
        await File.WriteAllTextAsync(Path.Combine(directory, GuidanceCorpus.ManifestFile), $"{manifest}\n", ct);
    }
}
