using System.Text.Json;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Infrastructure.GovUk;

public static class CorpusWriter
{
    /// <summary>
    /// Makes a directory hold exactly this corpus. It is written beside the directory and takes its place when it
    /// is whole, so what stops the writing leaves the old one.
    /// </summary>
    public static async Task WriteAsync(string directory, GuidanceCorpus corpus, CancellationToken ct)
    {
        string written = $"{Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory))}.new";
        Remove(written);
        Directory.CreateDirectory(written);
        try
        {
            foreach (CorpusDocument document in corpus.Documents)
            {
                string file = Path.Combine(written, GuidanceCorpus.FileNameOf(document.Entry.Id));
                await File.WriteAllTextAsync(file, document.Markdown, ct);
            }

            string manifest = JsonSerializer.Serialize(
                corpus.Documents.Select(document => document.Entry),
                GuidanceCorpus.ManifestJson);
            await File.WriteAllTextAsync(Path.Combine(written, GuidanceCorpus.ManifestFile), $"{manifest}\n", ct);

            Remove(directory);
            Directory.Move(written, directory);
        }
        finally
        {
            Remove(written);
        }
    }

    private static void Remove(string directory)
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
