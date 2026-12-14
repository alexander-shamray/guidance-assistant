using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GuidanceAssistant.Evals.Recording;

/// <summary>
/// The recordings in a directory: a file for each reply, so that a reviewer can read them, and one for all the
/// vectors, which nobody can. Not for use by two threads.
/// </summary>
public sealed class RecordingStore(string directory)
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
    private Dictionary<string, float[]>? _vectors;

    private Dictionary<string, float[]> Vectors => _vectors ??= ReadVectors();

    public ChatRecording? FindReply(string kind, string key)
    {
        string path = PathOf(kind, key);
        if (!File.Exists(path))
            return null;

        _used.Add(path);
        return JsonSerializer.Deserialize<ChatRecording>(File.ReadAllText(path), Json);
    }

    /// <summary>Writes the reply at once: it took a model seconds, and a run can stop half way.</summary>
    public void Add(string kind, string key, ChatRecording reply)
    {
        string path = PathOf(kind, key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{JsonSerializer.Serialize(reply, Json)}\n");
        _used.Add(path);
    }

    public float[]? FindVector(string key)
    {
        if (!Vectors.TryGetValue(key, out float[]? vector))
            return null;

        _used.Add(key);
        return vector;
    }

    public void AddVector(string key, float[] vector)
    {
        Vectors[key] = vector;
        _used.Add(key);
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
            .Select(entry => JsonSerializer.Serialize(new VectorLine(entry.Key, Bytes(entry.Value)), JsonLine));
        File.WriteAllText(_vectorFile, string.Concat(lines.Select(line => $"{line}\n")));
    }

    private string PathOf(string kind, string key) => Path.Combine(_directory, kind, $"{key}.json");

    private Dictionary<string, float[]> ReadVectors() => !File.Exists(_vectorFile)
        ? []
        : File.ReadLines(_vectorFile)
            .Select(line => JsonSerializer.Deserialize<VectorLine>(line, JsonLine)!)
            .ToDictionary(line => line.Key, line => MemoryMarshal.Cast<byte, float>(line.Vector).ToArray());

    private static byte[] Bytes(float[] vector) => MemoryMarshal.AsBytes(vector.AsSpan()).ToArray();

    private sealed record VectorLine(string Key, byte[] Vector);
}
