namespace GuidanceAssistant.Core.Ingestion;

public sealed record IngestReport(int Embedded, int Unchanged, int Deleted);
