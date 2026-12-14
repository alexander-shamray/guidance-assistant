namespace GuidanceAssistant.Core.Corpus;

/// <summary>Where one document came from, and the hash its text must have.</summary>
/// <param name="Id">The document's path on GOV.UK.</param>
/// <param name="UpdatedOn">The date GOV.UK shows on the page. A small change to the page does not move it.</param>
public sealed record ManifestEntry(
    string Id,
    string Title,
    Uri SourceUrl,
    DateOnly UpdatedOn,
    DateOnly RetrievedOn,
    string Licence,
    string ContentHash);
