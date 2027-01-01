using System.Security.Cryptography;
using System.Text;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A sentence of a passage, found by its own meaning where the passage is about something else.</summary>
/// <param name="Id">Made from the passage's id and the text, so either one changing gives another vector.</param>
public sealed record PassageSentence(string Id, string PassageId, string Text)
{
    public static IEnumerable<PassageSentence> Of(GuidanceChunk passage) => MarkdownCutter
        .Sentences(passage.Text)
        .Distinct()
        .Select(text => new PassageSentence($"{passage.Id}/{HashOf(text)}", passage.Id, text));

    private static string HashOf(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
}
