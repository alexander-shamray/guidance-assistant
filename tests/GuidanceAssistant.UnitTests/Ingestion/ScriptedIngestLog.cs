using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

/// <summary>Says which version is ready as it was told to, and loses its lock when it was told to.</summary>
internal sealed class ScriptedIngestLog(Func<string?> ready, int lostAt = int.MaxValue) : IIngestLog, IIngestLock
{
    private int _asked;

    public bool Completed { get; private set; }

    public Task<IIngestLock> LockAsync(string collection, CancellationToken ct) => Task.FromResult<IIngestLock>(this);

    public Task EnsureHeldAsync(CancellationToken ct) =>
        ++_asked >= lostAt ? throw new InvalidOperationException("The lock is lost.") : Task.CompletedTask;

    public Task<int> StartedAsync(string collection, string version, CancellationToken ct) => Task.FromResult(1);

    public Task CompletedAsync(int run, CancellationToken ct)
    {
        Completed = true;
        return Task.CompletedTask;
    }

    public Task<string?> ReadyVersionAsync(string collection, CancellationToken ct) => Task.FromResult(ready());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
