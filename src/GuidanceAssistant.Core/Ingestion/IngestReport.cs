namespace GuidanceAssistant.Core.Ingestion;

/// <summary>What an ingest did, in passages and sentences together.</summary>
public sealed record IngestReport(int Embedded, int Unchanged, int Deleted);
