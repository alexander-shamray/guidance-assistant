using GuidanceAssistant.Core.Answering;

namespace GuidanceAssistant.UnitTests.Answering;

public sealed class QuoteMatcherTests
{
    private const string Table = "| Band | Income | Rate |\n| --- | --- | --- |\n| Personal Allowance | Up to £12,570 | 0% |";

    private const string List =
        "You must register if either:\n\n- your turnover goes over £90,000\n- you expect it to";

    [Theory]
    [InlineData("You must register for VAT.", "must register for VAT")]
    [InlineData("You\u00a0must register for VAT.", "You must register")]
    [InlineData("You must register for VAT.", "You\u202fmust register")]
    [InlineData("You must register\nfor VAT.", "must register for VAT")]
    [InlineData("You must register for VAT.", "must  register\n for VAT")]
    [InlineData("If you’re a ‘sole trader’", "you're a 'sole trader'")]
    [InlineData("the “effective date” of registration", "\"effective date\" of registration")]
    [InlineData(Table, "Personal Allowance Up to £12,570 0%")]
    [InlineData(Table, "| Personal Allowance | Up to £12,570 |")]
    [InlineData("You must register for VAT.", "  You must register  ")]
    [InlineData(List, "You must register if either: your turnover goes over £90,000 you expect it to")]
    [InlineData(List, "You must register if either:\n\n- your turnover goes over £90,000\n- you expect it to")]
    [InlineData(List, "You must register if either: - your turnover goes over £90,000 - you expect it to")]
    [InlineData(List, "* your turnover goes over £90,000\n* you expect it to")]
    [InlineData(List, "• your turnover goes over £90,000\n• you expect it to")]
    [InlineData("It is the later of:\n\n- 12 months\n- the next return", "- 12 months")]
    [InlineData("Then:\n\n  - the first one\n  - the second one", "Then: the first one the second one")]
    public void A_quote_that_differs_only_in_its_layout_is_found(string source, string quote) =>
        QuoteMatcher.Contains(source, quote).ShouldBeTrue();

    [Theory]
    [InlineData(Table, "Personal Allowance Up to £12,750 0%")]
    [InlineData("You must register for VAT.", "you must register for VAT")]
    [InlineData("You must register for VAT.", "You must register for VAT!")]
    [InlineData("You must register for VAT.", "You should register for VAT")]
    [InlineData("You must not register for VAT.", "You must register for VAT")]
    [InlineData(List, "You must register if either: you expect it to")]
    [InlineData("It falls to\n-5% of the profit", "It falls to 5% of the profit")]
    [InlineData("the band is 20 - 40% of income", "the band is 20 40% of income")]
    public void A_quote_that_says_something_else_is_not_found(string source, string quote) =>
        QuoteMatcher.Contains(source, quote).ShouldBeFalse();

    [Theory]
    [InlineData("turnover goes over £90,000.", "turnover goes over £90")]
    [InlineData("turnover goes over £90,000.", "turnover goes over £9")]
    [InlineData("turnover goes over £90,000.", "turnover goes over £90,")]
    [InlineData("income of £125,140 or above", "25,140 or above")]
    [InlineData("income of £125,140 or above", "140 or above")]
    [InlineData("a fine of £10.50 a day", "a fine of £10")]
    [InlineData("the rate of tax is 20% of profit", "the rate of tax is 20")]
    [InlineData("you are ineligible for relief", "eligible for relief")]
    [InlineData("a person who is self-employed pays", "employed pays")]
    [InlineData("a person who is self-employed pays", "who is self")]
    public void A_quote_cut_inside_a_word_or_a_number_is_not_found(string source, string quote) =>
        QuoteMatcher.Contains(source, quote).ShouldBeFalse();

    [Theory]
    [InlineData("turnover goes over £90,000.", "goes over £90,000")]
    [InlineData("turnover goes over £90,000, or will", "goes over £90,000")]
    [InlineData("income of £125,140 or above", "125,140 or above")]
    [InlineData("the rate (20% of profit) applies", "20% of profit")]
    [InlineData("ineligible for relief, or eligible for relief", "eligible for relief")]
    [InlineData("‘Sole trader’ is the term", "Sole trader")]
    public void A_quote_between_whole_words_is_found(string source, string quote) =>
        QuoteMatcher.Contains(source, quote).ShouldBeTrue();

    [Theory]
    [InlineData("register")]
    [InlineData("VAT for   ")]
    [InlineData("| | | | | | |")]
    [InlineData("")]
    public void A_quote_too_short_to_prove_anything_is_not_found(string quote) =>
        QuoteMatcher.Contains("You must register VAT for | | | | | | | now.", quote).ShouldBeFalse();

    [Theory]
    [InlineData("by 5 June", false)]
    [InlineData("by 15 June", true)]
    public void A_quote_of_ten_characters_is_long_enough(string quote, bool found) =>
        QuoteMatcher.Contains($"You must pay {quote}.", quote).ShouldBe(found);
}
