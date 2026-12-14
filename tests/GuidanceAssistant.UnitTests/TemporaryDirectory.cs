namespace GuidanceAssistant.UnitTests;

/// <summary>A directory of one test's own, deleted with it.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("guidance-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
