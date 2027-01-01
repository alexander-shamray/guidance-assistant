using GuidanceAssistant.Core.Retrieval;

namespace GuidanceAssistant.UnitTests.Retrieval;

public sealed class GuidanceDateTests
{
    [Theory]
    [InlineData("due on 31 January 2027 for?")]
    [InlineData("due on 31st january 2027?")]
    [InlineData("from\n31\nJanuary 2027.")]
    public void A_full_date_is_found_however_it_is_spaced(string text) =>
        GuidanceDate.In(text).ShouldBe([new DateOnly(2027, 1, 31)]);

    [Theory]
    [InlineData("by 31 January")]
    [InlineData("in January 2027")]
    [InlineData("on 31 February 2027")]
    [InlineData("for 12 months 2027")]
    public void What_is_no_full_date_is_not(string text) => GuidanceDate.In(text).ShouldBeEmpty();

    [Fact]
    public void Each_date_counts_once() =>
        GuidanceDate.In("From 6 April 2026 to 31 January 2027, and after 31 January 2027.")
            .ShouldBe([new DateOnly(2026, 4, 6), new DateOnly(2027, 1, 31)], ignoreOrder: true);
}
