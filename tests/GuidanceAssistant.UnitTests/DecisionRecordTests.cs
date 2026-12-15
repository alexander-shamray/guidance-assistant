using System.Text.RegularExpressions;

namespace GuidanceAssistant.UnitTests;

public sealed partial class DecisionRecordTests
{
    private static readonly string Directory = RepositoryRoot.Combine("docs", "adr");

    private static readonly (string File, string Title)[] Records =
    [
        .. System.IO.Directory.GetFiles(Directory, "*.md")
            .Select(path => (File: Path.GetFileName(path), Title: File.ReadLines(path).First()))
            .Where(record => record.File != "README.md")
            .OrderBy(record => record.File, StringComparer.Ordinal),
    ];

    [Fact]
    public void Each_number_is_taken_once_and_the_title_has_it_too()
    {
        Records.ShouldNotBeEmpty();
        Records.ShouldAllBe(record => FileName().IsMatch(record.File));
        Records.Select(record => record.File[..4]).ShouldBeUnique();
        foreach ((string file, string title) in Records)
            title.ShouldStartWith($"# {file[..4].TrimStart('0')}. ");
    }

    [Fact]
    public void The_index_lists_every_record_in_order_by_its_title()
    {
        File.ReadLines(Path.Combine(Directory, "README.md"))
            .Where(line => line.StartsWith('|'))
            .Skip(2)
            .ShouldBe(Records.Select(record =>
            {
                string[] title = record.Title[2..].Split(". ", 2);
                return $"| [{title[0]}]({record.File}) | {title[1]} |";
            }));
    }

    [GeneratedRegex(@"^\d{4}(-[a-z0-9]+)+\.md$")]
    private static partial Regex FileName();
}
