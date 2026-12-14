using System.Text.Json;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Infrastructure.GovUk;

public static class CorpusWriter
{
    /// <summary>
    /// Makes a directory hold exactly this corpus. It is written beside the directory and takes its place when it
    /// is whole. The old one is moved away first and deleted last, so what stops this leaves one of the two whole.
    /// </summary>
    public static async Task WriteAsync(string directory, GuidanceCorpus corpus, CancellationToken ct)
    {
        string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string written = $"{target}.new";
        string replaced = $"{target}.old";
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

            Swap(target, written, replaced);
        }
        finally
        {
            Remove(written);
        }
    }

    private static void Swap(string target, string written, string replaced)
    {
        bool replaces = Directory.Exists(target);
        if (replaces)
        {
            Remove(replaced);
            Directory.Move(target, replaced);
        }

        try
        {
            Directory.Move(written, target);
        }
        catch when (replaces)
        {
            Directory.Move(replaced, target);
            throw;
        }

        Remove(replaced);
    }

    private static void Remove(string directory)
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
