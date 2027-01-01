namespace GuidanceAssistant.UnitTests;

public sealed class RulesetProofTests
{
    [Fact]
    public void Fails_so_that_main_refuses_the_pull_request_that_carries_it()
    {
        string solution = Path.GetFileName(RepositoryRoot.Combine("GuidanceAssistant.slnx"));

        solution.ShouldBe("a name no solution here has");
    }
}
