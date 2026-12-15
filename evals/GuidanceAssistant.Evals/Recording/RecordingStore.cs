using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GuidanceAssistant.Evals.Recording;

/// <summary>The recordings in a directory: a file for each reply, so that a reviewer can read them, and one for
/// all the vectors, which nobody can. A reply's file is named after what it is about, so that a new reply to a
/// changed request stands in the diff beside the old one. Not for use by two threads.</summary>
/// <param name="forget">Begins as though nothing had been recorded, to record all of it again.</param>
public sealed class RecordingStore(string directory, bool forget = false)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions JsonLine = new(JsonSerializerDefaults.Web);

    // Full, because the paths of what was used are compared with the paths that are found.
    private readonly string _directory = Path.GetFullPath(directory);
    private readonly string _vectorFile = Path.Combine(Path.GetFullPath(directory), "embeddings.jsonl");
    private readonly HashSet<string> _used = [];
    private Dictionary<(string Kind, string Request), (string Path, ChatRecording Reply)>? _replies;
    private Dictionary<string, float[]>? _vectors;

    // The file without its half written last line, until something is added to it.
    private string? _repaired;

    private Dictionary<(string Kind, string Request), (string Path, ChatRecording Reply)> Replies =>
        _replies ??= forget ? [] : ReadReplies();

    private Dictionary<string, float[]> Vectors => _vectors ??= forget ? [] : ReadVectors();

    public ChatRecording? FindReply(string kind, string request)
    {
        if (!Replies.TryGetValue((kind, request), out (string Path, ChatRecording Reply) found))
            return null;

        _used.Add(found.Path);
        return found.Reply;
    }

    /// <summary>Writes the reply at once: it took a model seconds, and a run can stop half way.</summary>
    /// <param name="subject">Names the file. What this run used already is kept, and the next gets a number.</param>
    public void Add(string kind, string subject, ChatRecording reply)
    {
        string path = PathOf(kind, subject);
        for (int number = 2; _used.Contains(path); number++)
            path = PathOf(kind, $"{subject}-{number}");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{JsonSerializer.Serialize(reply, Json)}\n");
        foreach ((string, string) replaced in
                 Replies.Where(entry => entry.Value.Path == path).Select(entry => entry.Key).ToList())
            Replies.Remove(replaced);
        Replies[(kind, reply.Request)] = (path, reply);
        _used.Add(path);
    }

    public float[]? FindVector(string request)
    {
        if (!Vectors.TryGetValue(request, out float[]? vector))
            return null;

        _used.Add(request);
        return vector;
    }

    /// <summary>Adds the vector to the file at once, as with a reply.</summary>
    public void AddVector(string request, float[] vector)
    {
        Vectors[request] = vector;
        _used.Add(request);
        Directory.CreateDirectory(_directory);
        if (_repaired is not null)
            File.WriteAllText(_vectorFile, _repaired);

        _repaired = null;
        File.AppendAllText(_vectorFile, Line(request, vector));
    }

    /// <summary>
    /// Writes the vectors and removes every recording that was not used, so it is for the end of a whole run only.
    /// </summary>
    public void Save()
    {
        Directory.CreateDirectory(_directory);
        foreach (string path in Directory.EnumerateFiles(_directory, "*.json", SearchOption.AllDirectories).ToList())
        {
            if (!_used.Contains(path))
                File.Delete(path);
        }

        IEnumerable<string> lines = Vectors
            .Where(entry => _used.Contains(entry.Key))
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => Line(entry.Key, entry.Value));
        File.WriteAllText(_vectorFile, string.Concat(lines));
    }

    private string PathOf(string kind, string name) => Path.Combine(_directory, kind, $"{name}.json");

    private Dictionary<(string Kind, string Request), (string Path, ChatRecording Reply)> ReadReplies()
    {
        Dictionary<(string Kind, string Request), (string Path, ChatRecording Reply)> replies = [];
        if (!Directory.Exists(_directory))
            return replies;

        foreach (string path in Directory.EnumerateFiles(_directory, "*.json", SearchOption.AllDirectories))
        {
            ChatRecording reply = JsonSerializer.Deserialize<ChatRecording>(File.ReadAllText(path), Json)!;
            string kind = Path.GetFileName(Path.GetDirectoryName(path)!);
            if (!replies.TryAdd((kind, reply.Request), (path, reply)))
            {
                throw new InvalidDataException(
                    $"{path} and {replies[(kind, reply.Request)].Path} answer the same request. Delete one of them.");
            }
        }

        return replies;
    }

    private Dictionary<string, float[]> ReadVectors()
    {
        Dictionary<string, float[]> vectors = [];
        if (!File.Exists(_vectorFile))
            return vectors;

        // A run that was killed can leave the last line half written.
        string text = File.ReadAllText(_vectorFile);
        string whole = text[..(text.LastIndexOf('\n') + 1)];
        _repaired = whole.Length < text.Length ? whole : null;

        // A run that stopped has added lines at the end, and the last one for a text is the newest.
        foreach (string json in whole.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            VectorLine line = JsonSerializer.Deserialize<VectorLine>(json, JsonLine)!;
            vectors[line.Request] = MemoryMarshal.Cast<byte, float>(line.Vector).ToArray();
        }

        return vectors;
    }

    private static string Line(string request, float[] vector)
    {
        byte[] bytes = MemoryMarshal.AsBytes(vector.AsSpan()).ToArray();
        return $"{JsonSerializer.Serialize(new VectorLine(request, bytes), JsonLine)}\n";
    }

    // Not "key": the secret scanner takes a property of that name with a hash in it for an API key.
    private sealed record VectorLine(string Request, byte[] Vector);
}
