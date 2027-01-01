using System.Data.Common;
using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class CorpusReadinessTests
{
    private sealed class DatabaseFailure : DbException;

    private static async Task<string?> FindProblemAsync(Func<string?> ready)
    {
        using InMemoryCollection<string, ChunkRecord> chunks =
            new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });

        return await new CorpusReadiness(new ScriptedIngestLog(ready), chunks, new CorpusChunks([], "expected"))
            .FindProblemAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_expected_version_is_no_problem() =>
        (await FindProblemAsync(() => "expected")).ShouldBeNull();

    [Fact]
    public async Task No_complete_ingest_is_told_from_another_version()
    {
        (await FindProblemAsync(() => null)).ShouldNotBeNull().ShouldStartWith("No ingest has completed.");
        (await FindProblemAsync(() => "other")).ShouldNotBeNull().ShouldContain("version other");
    }

    [Fact]
    public async Task Only_a_failure_of_the_database_is_a_problem_of_the_corpus()
    {
        (await FindProblemAsync(() => throw new DatabaseFailure())).ShouldNotBeNull().ShouldContain("cannot be read");
        (await FindProblemAsync(() => throw new InvalidOperationException("Wrapped.", new DatabaseFailure())))
            .ShouldNotBeNull()
            .ShouldContain("cannot be read");
        await Should.ThrowAsync<InvalidOperationException>(
            () => FindProblemAsync(() => throw new InvalidOperationException("Another.")));
    }
}
