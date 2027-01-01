using System.Text;
using FluentValidation;

namespace GuidanceAssistant.Core.Asking;

public sealed class AskQueryValidator : AbstractValidator<AskQuery>
{
    public const int LongestQuestion = 1000;

    /// <summary>
    /// In UTF-8. A text is at most as many tokens as it has bytes, and English has one byte to a character, so this
    /// bounds what a question in a script of three bytes to a character takes of the model's context.
    /// </summary>
    public const int MostBytes = 2000;

    public AskQueryValidator() => RuleFor(query => query.Question)
        .Cascade(CascadeMode.Stop)
        .NotEmpty()
        .MaximumLength(LongestQuestion)
        .Must(question => Encoding.UTF8.GetByteCount(question) <= MostBytes)
        .WithMessage($"The question must be {MostBytes} bytes or fewer in UTF-8.");
}
