using System.Globalization;
using System.Text.RegularExpressions;

namespace GuidanceAssistant.Core.Retrieval;

/// <summary>Full dates as GOV.UK writes them, such as 31 January 2027.</summary>
public static partial class GuidanceDate
{
    public static IReadOnlySet<DateOnly> In(string text)
    {
        HashSet<DateOnly> dates = [];
        foreach (Match match in Written().Matches(text))
        {
            string date = $"{match.Groups["day"]} {match.Groups["month"]} {match.Groups["year"]}";
            if (DateOnly.TryParseExact(
                date,
                "d MMMM yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly found))
            {
                dates.Add(found);
            }
        }

        return dates;
    }

    [GeneratedRegex(
        @"\b(?<day>[0-9]{1,2})(?:st|nd|rd|th)?\s+(?<month>[a-z]+)\s+(?<year>[0-9]{4})\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Written();
}
