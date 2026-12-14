using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuidanceAssistant.Core.Corpus;

namespace GuidanceAssistant.Infrastructure.GovUk;

/// <summary>Reads guides and manuals from the GOV.UK content API.</summary>
public sealed class GovUkClient(HttpClient http, TimeProvider clock)
{
    public static readonly Uri Site = new("https://www.gov.uk/");

    private const string Licence = "OGL-UK-3.0";

    private static readonly TimeSpan BetweenRequests = TimeSpan.FromMilliseconds(200);

    private static readonly JsonSerializerOptions Json =
        new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>
    /// A client for the API at an address. It follows no redirect: a page that has moved is for a person to look
    /// at, because what stands at the new address may be another page.
    /// </summary>
    public static HttpClient CreateHttp(Uri address)
    {
        HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = address };
        http.DefaultRequestHeaders.Add("User-Agent", "guidance-assistant");
        return http;
    }

    /// <summary>One document per part of a guide and per section of a manual. Any failure fails the whole.</summary>
    public async Task<IReadOnlyList<CorpusDocument>> FetchAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        List<CorpusDocument> documents = [];
        foreach (string path in paths)
        {
            GovUkPage page = await GetAsync(path, ct);
            switch (page)
            {
                case { DocumentType: "guide", Details.Parts: { } parts }:
                    documents.AddRange(parts.Select(part => Document($"{path}/{part.Slug}", page, part.Title, part.Body)));
                    break;

                case { DocumentType: "manual", Details.ChildSectionGroups: { } groups }:
                    foreach (SectionLink link in groups.SelectMany(group => group.ChildSections))
                    {
                        string sectionPath = link.BasePath.TrimStart('/');
                        GovUkPage section = await GetAsync(sectionPath, ct);
                        documents.Add(Document(
                            sectionPath,
                            section with { Title = page.Title },
                            section.Title,
                            section.Details.Body ?? ""));
                    }

                    break;

                default:
                    throw new InvalidDataException($"'{path}' is a {page.DocumentType}, not a guide or a manual.");
            }
        }

        return documents;
    }

    private async Task<GovUkPage> GetAsync(string path, CancellationToken ct)
    {
        await Task.Delay(BetweenRequests, ct);

        using HttpResponseMessage response = await http.GetAsync(new Uri($"api/content/{path}", UriKind.Relative), ct);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException(
                $"GOV.UK answered {(int)response.StatusCode} for '{path}'.",
                inner: null,
                response.StatusCode);
        }

        GovUkPage page = await response.Content.ReadFromJsonAsync<GovUkPage>(Json, ct)
            ?? throw new InvalidDataException($"GOV.UK answered nothing for '{path}'.");

        return page.WithdrawnNotice is null or { Explanation: null, WithdrawnAt: null }
            ? page
            : throw new InvalidDataException($"GOV.UK has withdrawn '{path}'.");
    }

    private CorpusDocument Document(string id, GovUkPage page, string title, string html)
    {
        string markdown = GovUkConverter.ToMarkdown(html);
        if (string.IsNullOrWhiteSpace(markdown))
            throw new InvalidDataException($"'{id}' has no text.");

        ManifestEntry entry = new(
            id,
            $"{page.Title.Trim()}: {title.Trim()}",
            new Uri(Site, id),
            DateOnly.FromDateTime(page.PublicUpdatedAt.DateTime),
            DateOnly.FromDateTime(clock.GetUtcNow().DateTime),
            Licence,
            GuidanceCorpus.HashOf(markdown));

        return new CorpusDocument(entry, markdown);
    }
}
