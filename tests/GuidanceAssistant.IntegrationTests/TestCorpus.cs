using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.IntegrationTests;

internal static class TestCorpus
{
    /// <summary>A corpus of the given documents, each titled after its id.</summary>
    public static GuidanceCorpus Of(params (string Id, string Markdown)[] documents) =>
        GuidanceCorpus.Of(documents.Select(d => new CorpusDocument(
            new ManifestEntry(
                d.Id,
                $"Title of {d.Id}",
                new Uri($"https://www.gov.uk/{d.Id}"),
                UpdatedOn: new DateOnly(2026, 4, 6),
                RetrievedOn: new DateOnly(2026, 12, 14),
                Licence: "OGL-UK-3.0",
                ContentHash: GuidanceCorpus.HashOf(d.Markdown)),
            d.Markdown)));
}
