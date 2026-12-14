using System.Globalization;
using GuidanceAssistant.Core.Prompting;

namespace GuidanceAssistant.UnitTests.Prompting;

public sealed class UkTaxYearTests
{
    private sealed class FixedClock(string utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("2026-04-05", "2025 to 2026")]
    [InlineData("2026-04-06", "2026 to 2027")]
    [InlineData("2026-12-31", "2026 to 2027")]
    [InlineData("2027-01-01", "2026 to 2027")]
    public void A_tax_year_starts_on_6_April(string date, string year) =>
        UkTaxYear.For(DateOnly.ParseExact(date, "yyyy-MM-dd")).ShouldBe(year);

    [Theory]
    [InlineData("2026-04-05T22:59:59Z", "2026-04-05")]
    [InlineData("2026-04-05T23:30:00Z", "2026-04-06")]
    [InlineData("2026-12-31T23:30:00Z", "2026-12-31")]
    public void Today_is_the_date_in_London(string utc, string date) =>
        UkTaxYear.TodayInLondon(new FixedClock(utc)).ShouldBe(DateOnly.ParseExact(date, "yyyy-MM-dd"));
}
