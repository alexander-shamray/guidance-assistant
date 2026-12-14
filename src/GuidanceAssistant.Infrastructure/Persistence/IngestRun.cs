namespace GuidanceAssistant.Infrastructure.Persistence;

public sealed class IngestRun
{
    /// <summary>Given by the database in the order the runs start, which no clock can be trusted to do.</summary>
    public int Id { get; init; }

    public required string Collection { get; init; }

    public required string Version { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }
}
