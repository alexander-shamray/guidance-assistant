using Common.Application;

namespace GuidanceAssistant.Core.Asking;

public static class AskErrors
{
    public static readonly Error InvalidAnswer = Error.Unavailable(
        "answer.invalid",
        "The model's answer could not be checked against the guidance, so it is not shown. Asking again may help.");

    public static readonly Error CorpusReplaced =
        CorpusNotReady("The passages in the database were replaced while the question was being answered.");

    public static Error ModelUnavailable(string message) => Error.Unavailable("model.unavailable", message);

    public static Error CorpusNotReady(string problem) => Error.Unavailable("corpus.notReady", problem);
}
