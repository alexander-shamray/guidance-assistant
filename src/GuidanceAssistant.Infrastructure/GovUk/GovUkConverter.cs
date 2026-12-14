using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ReverseMarkdown;

namespace GuidanceAssistant.Infrastructure.GovUk;

/// <summary>Turns the HTML of a GOV.UK page into the Markdown the corpus holds.</summary>
public static partial class GovUkConverter
{
    private const string Wrappers = "a, abbr, b, code, em, i, li > p:only-child, span, strong, sub, sup";

    /// <summary>
    /// Keeps headings, lists and tables, and reduces everything inside a line to its words, so that a quotation
    /// can be compared with the text as a reader sees it.
    /// </summary>
    public static string ToMarkdown(string html)
    {
        using IDocument document = new HtmlParser().ParseDocument(html);

        foreach (IElement wordless in document.QuerySelectorAll("img, svg, .govuk-button").ToList())
            wordless.Remove();

        foreach (IElement wrapper in document.QuerySelectorAll(Wrappers).ToList())
            wrapper.Replace([.. wrapper.ChildNodes]);

        Config config = new()
        {
            Formatting = { RemoveComments = true },
            Tables = { CellListHandling = Config.TableCellListHandlingOption.InlineText },
        };
        string markdown = new Converter(config).Convert(document.Body!.InnerHtml);

        // The converter escapes these and has no option not to. A reader of the page sees no backslash.
        markdown = markdown
            .Replace(@"\*", "*", StringComparison.Ordinal)
            .Replace(@"\_", "_", StringComparison.Ordinal);

        // It breaks a line inside a table cell with HTML.
        markdown = LineBreaks().Replace(markdown, " ");

        return $"{markdown.Replace('\u00a0', ' ').ReplaceLineEndings("\n").Trim()}\n";
    }

    [GeneratedRegex("(<br>)+")]
    private static partial Regex LineBreaks();
}
