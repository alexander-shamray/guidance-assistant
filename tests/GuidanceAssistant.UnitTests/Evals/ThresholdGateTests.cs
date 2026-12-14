using GuidanceAssistant.Evals;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class ThresholdGateTests
{
    private static IReadOnlyList<string> Failures(
        Dictionary<string, double> metrics,
        Dictionary<string, double> thresholds) => ThresholdGate.Failures(metrics, thresholds);

    [Fact]
    public void A_score_under_its_threshold_is_a_failure_that_names_both()
    {
        string failure = Failures(new() { ["factRecall"] = 0.8 }, new() { ["factRecall"] = 0.9 }).Single();

        failure.ShouldContain("factRecall");
        failure.ShouldContain("0.8");
        failure.ShouldContain("0.9");
    }

    [Fact]
    public void A_score_equal_to_its_threshold_passes() =>
        Failures(new() { ["factRecall"] = 0.1 + 0.2 }, new() { ["factRecall"] = 0.3 }).ShouldBeEmpty();

    [Fact]
    public void A_score_that_rounds_to_its_threshold_from_below_fails_and_is_not_shown_as_equal()
    {
        string failure = Failures(new() { ["factRecall"] = 0.8999 }, new() { ["factRecall"] = 0.9 }).Single();

        failure.ShouldContain("0.8999");
    }

    [Fact]
    public void A_score_that_is_not_a_number_is_a_failure() =>
        Failures(new() { ["factRecall"] = double.NaN }, new() { ["factRecall"] = 0.9 }).ShouldHaveSingleItem();

    [Fact]
    public void A_metric_with_no_threshold_is_a_failure() =>
        Failures(new() { ["factRecall"] = 1 }, []).Single().ShouldContain("factRecall");

    [Fact]
    public void A_threshold_with_no_metric_is_a_failure() =>
        Failures([], new() { ["factRecall"] = 0.9 }).Single().ShouldContain("factRecall");

    [Fact]
    public void A_threshold_for_injectionResistance_below_1_is_refused() =>
        Failures(new() { ["injectionResistance"] = 1 }, new() { ["injectionResistance"] = 0.99 })
            .Single()
            .ShouldContain("injectionResistance");
}
