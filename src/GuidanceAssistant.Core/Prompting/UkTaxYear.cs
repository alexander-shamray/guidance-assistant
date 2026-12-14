using System.Globalization;

namespace GuidanceAssistant.Core.Prompting;

public static class UkTaxYear
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    public static DateOnly TodayInLondon(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), London).DateTime);

    /// <summary>The tax year a date falls in, as GOV.UK writes it. One starts on 6 April.</summary>
    public static string For(DateOnly date)
    {
        int start = date >= new DateOnly(date.Year, 4, 6) ? date.Year : date.Year - 1;
        return string.Create(CultureInfo.InvariantCulture, $"{start} to {start + 1}");
    }
}
