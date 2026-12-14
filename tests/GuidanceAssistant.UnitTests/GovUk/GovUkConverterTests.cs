using GuidanceAssistant.Infrastructure.GovUk;

namespace GuidanceAssistant.UnitTests.GovUk;

public sealed class GovUkConverterTests
{
    [Theory]
    [InlineData("""<p>See <a href="/vat">the VAT guide</a> first.</p>""", "See the VAT guide first.\n")]
    [InlineData("""<p>Pay <abbr title="Value Added Tax">VAT</abbr> now.</p>""", "Pay VAT now.\n")]
    [InlineData("""<p><a href="/a">the allowance (<abbr title="x">AIA</abbr>)</a>.</p>""", "the allowance (AIA).\n")]
    [InlineData("<p>Pay <strong>by <em>31</em> January</strong>, <code>SA100</code> m<sup>2</sup>.</p>", "Pay by 31 January, SA100 m2.\n")]
    [InlineData("<p>£90,000\u00a0a year</p>", "£90,000 a year\n")]
    [InlineData("<p>£90,000&nbsp;a year</p>", "£90,000 a year\n")]
    [InlineData("""<p>Before</p><img src="/x.png" alt="a chart"><p>After</p>""", "Before\n\nAfter\n")]
    [InlineData("""<p>Start<svg><path d="M0 0"></path></svg></p>""", "Start\n")]
    public void Inline_markup_leaves_only_its_text(string html, string markdown) =>
        GovUkConverter.ToMarkdown(html).ShouldBe(markdown);

    [Fact]
    public void Headings_keep_their_level() =>
        GovUkConverter
            .ToMarkdown("""<h2 id="when">When to pay</h2><p>Now.</p><h3 id="late">If late</h3><p>Then.</p>""")
            .ShouldBe("## When to pay\n\nNow.\n\n### If late\n\nThen.\n");

    [Fact]
    public void A_list_keeps_its_items() =>
        GovUkConverter
            .ToMarkdown("<p>Either:</p>\n\n<ul>\n  <li>one <a href=\"/b\">more</a>\n</li>\n  <li>two</li>\n</ul>")
            .ShouldBe("Either:\n\n- one more\n- two\n");

    [Fact]
    public void A_list_of_paragraphs_is_as_tight_as_any_other() =>
        GovUkConverter
            .ToMarkdown("<ul>\n  <li>\n    <p>one</p>\n  </li>\n  <li>\n    <p>two</p>\n  </li>\n</ul>\n<p>After.</p>")
            .ShouldBe("- one\n- two\n\nAfter.\n");

    [Fact]
    public void A_button_leaves_nothing() =>
        GovUkConverter
            .ToMarkdown("""<p>Online.</p><p><a class="gem-c-button govuk-button" href="/go">Start now <svg/></a></p>""")
            .ShouldBe("Online.\n");

    [Fact]
    public void A_table_stays_a_table()
    {
        const string html = """
            <table>
              <thead>
                <tr><th scope="col">Band</th><th scope="col">Rate</th></tr>
              </thead>
              <tbody>
                <tr><th scope="row">Basic</th><td>20%</td></tr>
                <tr><th scope="row">Higher</th><td>40%</td></tr>
              </tbody>
            </table>
            """;

        GovUkConverter.ToMarkdown(html).ShouldBe("""
            | Band | Rate |
            | --- | --- |
            | Basic | 20% |
            | Higher | 40% |

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_list_in_a_table_cell_stays_on_its_line() =>
        GovUkConverter
            .ToMarkdown(
                "<table><thead><tr><th>Step</th></tr></thead>"
                + "<tbody><tr><td>Do:\n<ul>\n<li>one</li>\n<li>two</li>\n</ul></td></tr></tbody></table>")
            .ShouldBe("| Step |\n| --- |\n| Do: - one - two |\n");

    [Fact]
    public void A_notice_is_a_paragraph_of_its_own() =>
        GovUkConverter
            .ToMarkdown("""<p>One.</p><div role="note" class="application-notice"><p>Note.</p></div><p>Two.</p>""")
            .ShouldBe("One.\n\nNote.\n\nTwo.\n");

    [Fact]
    public void Punctuation_is_not_escaped() =>
        GovUkConverter
            .ToMarkdown("<p>Use form_64-8 (10% * 2) [see below] #1.</p>")
            .ShouldBe("Use form_64-8 (10% * 2) [see below] #1.\n");
}
