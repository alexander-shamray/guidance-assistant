using DotNet.Testcontainers.Containers;
using GuidanceAssistant.IntegrationTests;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace GuidanceAssistant.IntegrationTests;

/// <summary>One SQL Server for the assembly, in which each test has a database of its own.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const int MostContainers = 3;

    private MsSqlContainer _sql = Build();

    /// <summary>A connection to a database that does not exist yet.</summary>
    public string NewDatabase() =>
        new SqlConnectionStringBuilder(_sql.GetConnectionString())
        {
            InitialCatalog = $"Guidance_{Guid.NewGuid():N}",

            // The client tries a database that does not exist again after ten seconds.
            ConnectRetryCount = 0,
        }.ConnectionString;

    /// <remarks>
    /// The engine can crash in its first second (https://github.com/microsoft/mssql-docker/issues/974), and it then
    /// leaves files on which every later start of the same container crashes too. Remove with CU12.
    /// </remarks>
    public async ValueTask InitializeAsync()
    {
        for (int container = 1; ; container++)
        {
            try
            {
                await _sql.StartAsync(TestContext.Current.CancellationToken);
                return;
            }
            catch (ContainerNotRunningException) when (container < MostContainers)
            {
                Console.WriteLine(
                    $"SQL Server container {container} died at start-up, and a new one takes its place: "
                    + "microsoft/mssql-docker#974, remove with CU12.");
                await _sql.DisposeAsync();
                _sql = Build();
            }
        }
    }

    public ValueTask DisposeAsync() => _sql.DisposeAsync();

    // The image of the local stack, so that Dependabot moves both with one line.
    private static MsSqlContainer Build()
    {
        string line = File
            .ReadLines(RepositoryRoot.Combine("deploy", "docker-compose.yml"))
            .Single(text => text.Contains("image: mcr.microsoft.com/mssql/server:", StringComparison.Ordinal));

        return new MsSqlBuilder(line.Split("image:")[1].Trim()).Build();
    }
}
