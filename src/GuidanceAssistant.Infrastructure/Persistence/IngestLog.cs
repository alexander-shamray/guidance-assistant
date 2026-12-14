using GuidanceAssistant.Core.Ingestion;
using Microsoft.EntityFrameworkCore;

namespace GuidanceAssistant.Infrastructure.Persistence;

internal sealed class IngestLog(GuidanceDbContext database, TimeProvider clock) : IIngestLog
{
    public async Task<Guid> StartedAsync(string collection, string corpusVersion, CancellationToken ct)
    {
        IngestRun run = new()
        {
            Id = Guid.CreateVersion7(),
            Collection = collection,
            CorpusVersion = corpusVersion,
            StartedAt = clock.GetUtcNow(),
        };
        database.Add(run);
        await database.SaveChangesAsync(ct);

        return run.Id;
    }

    public async Task CompletedAsync(Guid run, CancellationToken ct)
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
            .OrderByDescending(r => r.StartedAt)
            .Select(r => new { r.CorpusVersion, r.CompletedAt })
            .FirstOrDefaultAsync(ct);

        return newest?.CompletedAt is null ? null : newest.CorpusVersion;
    }
}
