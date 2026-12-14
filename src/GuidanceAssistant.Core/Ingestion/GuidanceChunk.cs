using System.Security.Cryptography;
using System.Text;

namespace GuidanceAssistant.Core.Ingestion;

/// <summary>A passage small enough to search for and to cite.</summary>
/// <param name="Id">
/// Made from what is embedded, so it stays the same when text around the passage changes, and another way to write
/// <see cref="TextToEmbed"/> gives every chunk a new one and a new vector.
/// </param>
/// <param name="HeadingPath">The document's title and the headings above the passage.</param>
public sealed record GuidanceChunk(string Id, string DocumentId, string HeadingPath, string Text)
{
    public string TextToEmbed => Embedded(HeadingPath, Text);

    public static string IdOf(string documentId, string headingPath, string text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(Embedded(headingPath, text)));
        return $"{documentId}#{Convert.ToHexStringLower(hash)[..12]}";
    }

    private static string Embedded(string headingPath, string text) => $"{headingPath}\n\n{text}";
}
