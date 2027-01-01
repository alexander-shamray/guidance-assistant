using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class RememberedReadinessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_look_that_its_caller_left_is_not_kept_and_lets_the_next_one_look()
    {
        using RememberedReadiness readiness = new(TimeProvider.System);
        using CancellationTokenSource caller = new();
        TaskCompletionSource started = new();
        Task<string?> left = readiness.FindProblemAsync(
            async ct =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return "never found";
            },
            caller.Token);
        await started.Task.WaitAsync(Ct);

        Task<string?> next = readiness.FindProblemAsync(_ => Task.FromResult<string?>("found"), Ct);
        next.IsCompleted.ShouldBeFalse();
        await caller.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => left);
        (await next.WaitAsync(TimeSpan.FromSeconds(30), Ct)).ShouldBe("found");
    }

    /// <summary>A database client can report a query that was cancelled as one that failed.</summary>
    [Fact]
    public async Task A_problem_found_after_the_caller_left_is_not_kept()
    {
        using RememberedReadiness readiness = new(TimeProvider.System);
        using CancellationTokenSource caller = new();

        Task<string?> left = readiness.FindProblemAsync(
            async _ =>
            {
                await caller.CancelAsync();
                return "The database cannot be read.";
            },
            caller.Token);

        await Should.ThrowAsync<OperationCanceledException>(() => left);
        (await readiness.FindProblemAsync(_ => Task.FromResult<string?>(null), Ct)).ShouldBeNull();
    }
}
