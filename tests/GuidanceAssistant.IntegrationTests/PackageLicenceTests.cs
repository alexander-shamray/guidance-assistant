using System.Text.Json;
using System.Xml.Linq;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>Reads what the restore left, so it sees the packages that come with others too.</summary>
public sealed class PackageLicenceTests
{
    private static readonly string[] Accepted = ["MIT", "Apache-2.0"];

    private static readonly string[] Published = ["runtime", "runtimeTargets", "native"];

    /// <summary>Packages whose own description names no licence of the list above, each read by a person.</summary>
    private static readonly Dictionary<string, string> Cleared = new()
    {
        ["Blueprint.Common.Application"] = "The author's own.",
        ["Blueprint.Common.Domain"] = "The author's own.",
        ["Blueprint.Common.Web"] = "The author's own.",
        ["Microsoft.Data.SqlClient.SNI.runtime"] = "Microsoft's terms, which let it be shipped with a program.",
    };

    [Fact]
    public void Every_package_in_the_image_has_a_licence_that_lets_it_be_handed_on()
    {
        Dictionary<string, string> licences = [];
        foreach (string project in new[] { "GuidanceAssistant.Api", "GuidanceAssistant.Ingestion" })
        {
            foreach ((string name, string folder) in Shipped(project))
                licences[name] = Licence(folder);
        }

        licences.Count.ShouldBeGreaterThan(50);
        licences
            .Where(package => !Accepted.Contains(package.Value) && !Cleared.ContainsKey(package.Key))
            .ShouldBeEmpty();
        Cleared.Keys.Except(licences.Keys).ShouldBeEmpty("These are cleared and no longer shipped.");
    }

    /// <summary>The packages with a file that is published, and not those that only help to compile.</summary>
    private static IEnumerable<(string Name, string Folder)> Shipped(string project)
    {
        using JsonDocument assets = JsonDocument.Parse(
            File.ReadAllText(RepositoryRoot.Combine("artifacts", "obj", project, "project.assets.json")));
        string root = assets.RootElement.GetProperty("packageFolders").EnumerateObject().First().Name;
        JsonElement libraries = assets.RootElement.GetProperty("libraries");

        return
        [
            .. assets.RootElement.GetProperty("targets").EnumerateObject()
                .SelectMany(target => target.Value.EnumerateObject())
                .Where(library => library.Value.GetProperty("type").GetString() == "package"
                    && Published.Any(kind => HasFile(library.Value, kind)))
                .Select(library => (
                    library.Name.Split('/')[0],
                    Path.Combine(root, libraries.GetProperty(library.Name).GetProperty("path").GetString()!))),
        ];

        static bool HasFile(JsonElement library, string kind) =>
            library.TryGetProperty(kind, out JsonElement files)
            && files.EnumerateObject().Any(file => !file.Name.EndsWith("_._", StringComparison.Ordinal));
    }

    /// <summary>The expression a package names, or what it gives in place of one.</summary>
    private static string Licence(string folder)
    {
        XElement? licence = XDocument.Load(Directory.GetFiles(folder, "*.nuspec").Single())
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "license");

        return licence is null ? "none"
            : licence.Attribute("type")?.Value == "expression" ? licence.Value
            : $"the file {licence.Value}";
    }
}
