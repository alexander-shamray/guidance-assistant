using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;

namespace GuidanceAssistant.IntegrationTests;

/// <summary>Reads what the restore left, so it sees the packages that come with others too.</summary>
public sealed class PackageLicenceTests
{
    private static readonly string[] Accepted = ["MIT", "Apache-2.0"];

    private static readonly string[] Published = ["runtime", "runtimeTargets", "native", "resource"];

    /// <summary>
    /// Packages that name no licence of the list above, with what they say instead. A person has read it: Blueprint's
    /// are the author's own, and Microsoft lets the last be shipped with a program. New terms have to be read again.
    /// </summary>
    private static readonly Dictionary<string, string> Cleared = new()
    {
        ["Blueprint.Common.Application"] = "none",
        ["Blueprint.Common.Domain"] = "none",
        ["Blueprint.Common.Web"] = "none",
        ["Microsoft.Data.SqlClient.SNI.runtime"] = "LICENSE.txt 9335E8BAD875DD7B",
    };

    [Fact]
    public void Every_package_in_the_image_has_a_licence_that_lets_it_be_handed_on()
    {
        (string Name, string Folder)[] shipped = Shipped();

        shipped.Length.ShouldBeGreaterThan(50);
        shipped
            .Select(package => (package.Name, package.Folder, Licence: Licence(package.Folder)))
            .Where(package => !Accepted.Contains(package.Licence)
                && Cleared.GetValueOrDefault(package.Name) != package.Licence)
            .ShouldBeEmpty();
        Cleared.Keys.Except(shipped.Select(package => package.Name))
            .ShouldBeEmpty("These are cleared and no longer shipped.");
    }

    /// <summary>What a licence asks to be kept with the files is its copyright line.</summary>
    [Fact]
    public void A_package_that_brings_no_copyright_line_has_one_in_the_repository()
    {
        Shipped()
            .Where(package => !Cleared.ContainsKey(package.Name)
                && Described(package.Folder, "copyright") is null
                && !Directory.EnumerateFiles(package.Folder)
                    .Any(file => Path.GetFileName(file).Contains("license", StringComparison.OrdinalIgnoreCase)))
            .Select(package => package.Name)
            .Where(name => !File.Exists(RepositoryRoot.Combine("deploy", "third-party", $"{name}.txt")))
            .ShouldBeEmpty();
    }

    private static (string Name, string Folder)[] Shipped() =>
        [.. Shipped("GuidanceAssistant.Api").Union(Shipped("GuidanceAssistant.Ingestion"))];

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

    /// <summary>The expression a package names, or the file it gives in place of one with the file's hash.</summary>
    private static string Licence(string folder)
    {
        XElement? licence = Described(folder, "license");

        return licence is null ? "none"
            : licence.Attribute("type")?.Value == "expression" ? licence.Value
            : $"{licence.Value} {Hash(Path.Combine(folder, licence.Value))}";

        static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))[..16];
    }

    private static XElement? Described(string folder, string element) =>
        XDocument.Load(Directory.GetFiles(folder, "*.nuspec").Single())
            .Descendants()
            .FirstOrDefault(found => found.Name.LocalName == element);
}
