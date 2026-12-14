namespace GuidanceAssistant.UnitTests;

/// <summary>Finds the checkout the tests run from, for those that read its committed data.</summary>
internal static class RepositoryRoot
{
    public static string Combine(params string[] parts)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GuidanceAssistant.slnx")))
            directory = directory.Parent;

        string root = directory?.FullName
            ?? throw new InvalidOperationException("The tests do not run from inside a checkout.");
        return Path.Combine([root, .. parts]);
    }
}
