namespace GuidanceAssistant.Core.Ingestion;

/// <summary>What a chunk is put together from.</summary>
/// <param name="Glue">What stands between it and the piece before it in the same chunk.</param>
/// <param name="Header">What it needs above it when it is the first of a chunk.</param>
internal sealed record MarkdownPiece(string Text, string Glue, string Header)
{
    public const string BetweenBlocks = "\n\n";
}
