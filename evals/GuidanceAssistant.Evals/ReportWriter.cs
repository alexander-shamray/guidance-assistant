using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuidanceAssistant.Evals;

public static class ReportWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Writes <c>latest.json</c> and <c>latest.html</c>.</summary>
    public static void Write(Report report, string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "latest.json"), JsonSerializer.Serialize(report, Json));
        File.WriteAllText(Path.Combine(directory, "latest.html"), Html(report));
    }

    public static string Text(Report report)
    {
        StringBuilder text = new();
        text.AppendLine(Summary(report)).AppendLine();
        foreach ((string name, string score, string threshold) in Rows(report))
            text.AppendLine(CultureInfo.InvariantCulture, $"{name,-22}{score,8}{threshold,8}");

        foreach (ReportedCase item in report.Cases.Where(item => item.Problems.Count + item.FirstErrors.Count > 0))
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{item.Id}: {item.Question}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  {item.Outcome}: {item.Answer}");
            foreach (string problem in item.Problems)
                text.AppendLine(CultureInfo.InvariantCulture, $"  - {problem}");
            foreach (string error in item.FirstErrors)
                text.AppendLine(CultureInfo.InvariantCulture, $"  Repaired: {error}");
            if (item.KnownFailure is not null)
                text.AppendLine(CultureInfo.InvariantCulture, $"  Known: {item.KnownFailure}");
        }

        text.AppendLine();
        foreach (string failure in report.Failures)
            text.AppendLine(CultureInfo.InvariantCulture, $"FAILED: {failure}");

        return text.ToString();
    }

    public static string Html(Report report)
    {
        StringBuilder page = new();
        page.Append(
            """
            <!DOCTYPE html>
            <html lang="en">
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width">
            <title>Evaluation of guidance-assistant</title>
            <style>
            :root { color-scheme: light dark }
            body { font: 1rem/1.5 system-ui; max-width: 60rem; margin: 2rem auto; padding: 0 1rem }
            table { border-collapse: collapse }
            td, th { text-align: left; padding: .25rem 1.5rem .25rem 0; border-bottom: 1px solid #8886 }
            article { margin: 1.5rem 0; overflow-wrap: anywhere }
            .problem { color: light-dark(#a40000, #ff9a8a) }
            </style>
            <h1>Evaluation of guidance-assistant</h1>
            """);
        page.Append(CultureInfo.InvariantCulture, $"\n<p>{Encode(Summary(report))}</p>\n");
        foreach (string failure in report.Failures)
            page.Append(CultureInfo.InvariantCulture, $"<p class=\"problem\">{Encode(failure)}</p>\n");

        page.Append("<table>\n<tr><th>Score</th><th>Value</th><th>Threshold</th></tr>\n");
        foreach ((string name, string score, string threshold) in Rows(report))
            page.Append(
                CultureInfo.InvariantCulture, $"<tr><td>{name}</td><td>{score}</td><td>{threshold}</td></tr>\n");

        page.Append("</table>\n");
        foreach (ReportedCase item in report.Cases.OrderBy(item => item.Problems.Count == 0))
        {
            page.Append(CultureInfo.InvariantCulture, $"<article>\n<h2>{Encode(item.Question)}</h2>\n");
            page.Append(CultureInfo.InvariantCulture, $"<p>{Encode(item.Id)}, {item.Kind}. {item.Outcome}.</p>\n");
            page.Append(CultureInfo.InvariantCulture, $"<p>{Encode(item.Answer)}</p>\n");
            foreach (string problem in item.Problems)
                page.Append(CultureInfo.InvariantCulture, $"<p class=\"problem\">{Encode(problem)}</p>\n");
            foreach (string error in item.FirstErrors)
                page.Append(CultureInfo.InvariantCulture, $"<p>Repaired: {Encode(error)}</p>\n");
            if (item.KnownFailure is not null)
                page.Append(CultureInfo.InvariantCulture, $"<p>Known: {Encode(item.KnownFailure)}</p>\n");

            page.Append("</article>\n");
        }

        return page.Append("</html>\n").ToString();
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    private static string Summary(Report report) => string.Create(
        CultureInfo.InvariantCulture,
        $"{report.Cases.Count} cases, {report.Pending} pending. "
        + $"Prompt {report.Subject.Prompt}, answered and judged by {string.Join(", ", report.Models)}, "
        + $"corpus {report.Subject.Corpus}, "
        + $"as of {report.Subject.AsOf:yyyy-MM-dd}. When recorded: p50 {report.LatencyP50Milliseconds} ms, "
        + $"p95 {report.LatencyP95Milliseconds} ms, {report.InputTokens} tokens in, {report.OutputTokens} out.");

    private static IEnumerable<(string Name, string Score, string Threshold)> Rows(Report report) =>
        report.Metrics.Select(metric => (
            metric.Key,
            metric.Value.ToString("0.000", CultureInfo.InvariantCulture),
            report.Thresholds.TryGetValue(metric.Key, out double threshold)
                ? threshold.ToString("0.000", CultureInfo.InvariantCulture)
                : "none"));
}
