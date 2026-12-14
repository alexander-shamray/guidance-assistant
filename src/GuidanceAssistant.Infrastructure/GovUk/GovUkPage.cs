namespace GuidanceAssistant.Infrastructure.GovUk;

/// <summary>What the content API says of a page, as far as it is used here.</summary>
internal sealed record GovUkPage(
    string DocumentType,
    string Title,
    DateTimeOffset PublicUpdatedAt,
    WithdrawnNotice? WithdrawnNotice,
    PageDetails Details);

/// <summary>An empty object on a page that stands.</summary>
internal sealed record WithdrawnNotice(string? Explanation, DateTimeOffset? WithdrawnAt);

/// <summary>A guide has parts, a manual has groups of sections, and a section has a body.</summary>
internal sealed record PageDetails(
    string? Body,
    IReadOnlyList<GuidePart>? Parts,
    IReadOnlyList<SectionGroup>? ChildSectionGroups);

internal sealed record GuidePart(string Slug, string Title, string Body);

internal sealed record SectionGroup(IReadOnlyList<SectionLink> ChildSections);

internal sealed record SectionLink(string BasePath);
