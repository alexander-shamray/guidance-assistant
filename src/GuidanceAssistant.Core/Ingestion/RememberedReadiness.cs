namespace GuidanceAssistant.Core.Ingestion;

/// <summary>
/// Keeps what was last found about the corpus for a moment, and looks again for one caller at a time. Anybody may
/// call a probe, and however often they do, it holds one connection to the database at most.
/// </summary>
public sealed class RememberedReadiness(TimeProvider clock) : IDisposable
{
    public static readonly TimeSpan Life = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _turn = new(1, 1);

    private Finding? _last;

    /// <param name="find">Looks for the problem. What it throws is not kept.</param>
    /// <returns>What <paramref name="find"/> returned, now or within <see cref="Life"/>.</returns>
    public async Task<string?> FindProblemAsync(Func<CancellationToken, Task<string?>> find, CancellationToken ct)
    {
        await _turn.WaitAsync(ct);
        try
        {
            if (_last is null || clock.GetElapsedTime(_last.At) >= Life)
            {
                string? problem = await find(ct);

                // A query that its caller cancelled can come back as a database that cannot be read.
                ct.ThrowIfCancellationRequested();
                _last = new Finding(problem, clock.GetTimestamp());
            }

            return _last.Problem;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();

    private sealed record Finding(string? Problem, long At);
}
