using GuidanceAssistant.Core.Ingestion;
using Microsoft.EntityFrameworkCore;

namespace GuidanceAssistant.Infrastructure.Persistence;

internal sealed class IngestLog(GuidanceDbContext database, TimeProvider clock) : IIngestLog
{
    public async Task<IIngestLock> LockAsync(string collection, CancellationToken ct) =>
        await IngestLock.TakeAsync(database.Database.GetConnectionString()!, collection, ct);

    public async Task<int> StartedAsync(string collection, string version, CancellationToken ct)
    {
        IngestRun run = new() { Collection = collection, Version = version, StartedAt = clock.GetUtcNow() };
        database.Add(run);
        await database.SaveChangesAsync(ct);

        return run.Id;
    }

    public async Task CompletedAsync(int run, CancellationToken ct)
    {
        DateTimeOffset now = clock.GetUtcNow();
        await database.IngestRuns
            .Where(r => r.Id == run)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.CompletedAt, now), ct);
    }

    public async Task<string?> ReadyVersionAsync(string collection, CancellationToken ct)
    {
        var newest = await database.IngestRuns
            .Where(r => r.Collection == collection)
            .OrderByDescending(r => r.Id)
            .Select(r => new { r.Version, r.CompletedAt })
            .FirstOrDefaultAsync(ct);

        return newest?.CompletedAt is null ? null : newest.Version;
    }
}
