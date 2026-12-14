using System.Data;
using GuidanceAssistant.Core.Ingestion;
using Microsoft.Data.SqlClient;

namespace GuidanceAssistant.Infrastructure.Persistence;

/// <summary>An application lock that belongs to the session of a connection of its own.</summary>
internal sealed class IngestLock : IIngestLock
{
    private readonly SqlConnection _session;
    private readonly string _collection;

    private IngestLock(SqlConnection session, string collection)
    {
        _session = session;
        _collection = collection;
    }

    public static async Task<IngestLock> TakeAsync(string connectionString, string collection, CancellationToken ct)
    {
        // Not pooled, so that closing the connection ends the session and the lock with it. Not reconnected, because
        // the new session would not hold the lock.
        SqlConnection session = new(new SqlConnectionStringBuilder(connectionString)
        {
            Pooling = false,
            ConnectRetryCount = 0,
        }.ConnectionString);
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
                ? new IngestLock(session, collection)
                : throw new InvalidOperationException($"Another ingest into {collection} is running.");
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    public async Task EnsureHeldAsync(CancellationToken ct)
    {
        if (!await IsHeldAsync(ct))
        {
            throw new InvalidOperationException(
                $"The lock on {_collection} was lost with its connection, so another ingest may have started. "
                + "Run this one again.");
        }
    }

    public ValueTask DisposeAsync() => _session.DisposeAsync();

    private async Task<bool> IsHeldAsync(CancellationToken ct)
    {
        if (_session.State != ConnectionState.Open)
            return false;

        await using SqlCommand command = _session.CreateCommand();
        command.CommandText = "SELECT APPLOCK_MODE('public', @Resource, 'Session')";
        command.Parameters.AddWithValue("@Resource", _collection);
        try
        {
            return await command.ExecuteScalarAsync(ct) is "Exclusive";
        }
        catch (SqlException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }
}
