using System.Data;
using GuidanceAssistant.Core.Ingestion;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GuidanceAssistant.Infrastructure.Persistence;

internal sealed class IngestLog(GuidanceDbContext database, TimeProvider clock) : IIngestLog
{
    public async Task<IAsyncDisposable> LockAsync(string collection, CancellationToken ct)
    {
        // Not pooled, so that closing the connection ends the session, and the lock with it.
        string connection = new SqlConnectionStringBuilder(database.Database.GetConnectionString())
        {
            Pooling = false,
        }.ConnectionString;
        SqlConnection session = new(connection);
        try
        {
            await session.OpenAsync(ct);
            await using SqlCommand command = session.CreateCommand();
            command.CommandText = "sp_getapplock";
            command.CommandType = CommandType.StoredProcedure;
            command.Parameters.AddWithValue("@Resource", collection);
            command.Parameters.AddWithValue("@LockMode", "Exclusive");
            command.Parameters.AddWithValue("@LockOwner", "Session");
            command.Parameters.AddWithValue("@LockTimeout", 0);
            SqlParameter result = command.Parameters.Add("@Result", SqlDbType.Int);
            result.Direction = ParameterDirection.ReturnValue;
            await command.ExecuteNonQueryAsync(ct);

            return (int)result.Value >= 0
                ? session
                : throw new InvalidOperationException($"Another ingest into {collection} is running.");
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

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
