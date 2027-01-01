using GuidanceAssistant.Core.Asking;

namespace GuidanceAssistant.UnitTests.Asking;

public sealed class AskQueryValidatorTests
{
    private static bool IsValid(string question) => new AskQueryValidator().Validate(new AskQuery(question)).IsValid;

    /// <summary>A character of several bytes can be as many tokens, and the limit of characters misses it.</summary>
    [Theory]
    [InlineData("\u0436", 1000, true)]
    [InlineData("\u20AC", 666, true)]
    [InlineData("\u20AC", 667, false)]
    public void A_question_has_two_thousand_bytes_at_most(string character, int count, bool valid) =>
        IsValid(string.Concat(Enumerable.Repeat(character, count))).ShouldBe(valid);

    [Fact]
    public void A_question_over_both_limits_is_told_of_one() =>
        new AskQueryValidator()
            .Validate(new AskQuery(new string('\u20AC', 1001)))
            .Errors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("1000 characters");
}
