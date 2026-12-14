namespace GuidanceAssistant.Infrastructure.Persistence;

public sealed class IngestRun
{
    public Guid Id { get; init; }

    public required string Collection { get; init; }

    public required string CorpusVersion { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; set; }
}
