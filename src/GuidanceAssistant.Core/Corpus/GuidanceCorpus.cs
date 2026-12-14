using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GuidanceAssistant.Core.Corpus;

/// <summary>The documents answers may rest on, and the version that names exactly this set of them.</summary>
public sealed class GuidanceCorpus
{
    public const string ManifestFile = "manifest.json";

    public static JsonSerializerOptions ManifestJson { get; } =
        new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    private readonly Dictionary<string, CorpusDocument> _byId;

    private GuidanceCorpus(IEnumerable<CorpusDocument> documents)
    {
        Documents = [.. documents.OrderBy(d => d.Entry.Id, StringComparer.Ordinal)];

        _byId = new Dictionary<string, CorpusDocument>(StringComparer.Ordinal);
        foreach (CorpusDocument document in Documents)
        {
            if (!_byId.TryAdd(document.Entry.Id, document))
                throw new InvalidDataException($"Two documents have the id '{document.Entry.Id}'.");
        }

        Version = Sha256(string.Join('\n', Documents.Select(d => $"{d.Entry.Id}:{d.Entry.ContentHash}")))[..12];
    }

    /// <summary>The same for the same ids and texts, and different for any others.</summary>
    public string Version { get; }

    /// <summary>In the order of their ids.</summary>
    public IReadOnlyList<CorpusDocument> Documents { get; }

    public CorpusDocument? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>Reads a directory, refusing one whose files and manifest do not say the same.</summary>
    public static GuidanceCorpus Load(string directory)
    {
        string manifest = Path.Combine(directory, ManifestFile);
        List<ManifestEntry> entries =
            JsonSerializer.Deserialize<List<ManifestEntry>>(File.ReadAllText(manifest), ManifestJson)
            ?? throw new InvalidDataException($"{manifest} holds no list of documents.");

        GuidanceCorpus corpus = new(entries.Select(entry => Read(directory, entry)));

        HashSet<string> listed = [.. entries.Select(entry => FileNameOf(entry.Id))];
        string? stray = Directory
            .EnumerateFiles(directory, "*.md")
            .Select(Path.GetFileName)
            .FirstOrDefault(name => !listed.Contains(name!));

        return stray is null
            ? corpus
            : throw new InvalidDataException($"{stray} is in {directory} and not in its manifest.");
    }

    public static GuidanceCorpus Merge(GuidanceCorpus first, GuidanceCorpus second) =>
        new([.. first.Documents, .. second.Documents]);

    /// <summary>The hash of a text whatever line endings a checkout gave it.</summary>
    public static string HashOf(string markdown) => Sha256(Normalise(markdown));

    public static string FileNameOf(string id) => $"{id.Replace("/", "__", StringComparison.Ordinal)}.md";

    private static CorpusDocument Read(string directory, ManifestEntry entry)
    {
        string file = Path.Combine(directory, FileNameOf(entry.Id));
        if (!File.Exists(file))
            throw new InvalidDataException($"The manifest lists '{entry.Id}', and {file} does not exist.");

        string markdown = Normalise(File.ReadAllText(file));

        return HashOf(markdown) == entry.ContentHash
            ? new CorpusDocument(entry, markdown)
            : throw new InvalidDataException($"The text of '{entry.Id}' is not the one its manifest entry describes.");
    }

    private static string Normalise(string text) => text.ReplaceLineEndings("\n");

    private static string Sha256(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
