using FluentValidation;

namespace GuidanceAssistant.Core.Asking;

public sealed class AskQueryValidator : AbstractValidator<AskQuery>
{
    public const int LongestQuestion = 1000;

    public AskQueryValidator() => RuleFor(query => query.Question).NotEmpty().MaximumLength(LongestQuestion);
}
