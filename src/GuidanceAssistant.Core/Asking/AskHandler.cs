using Common.Application;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Core.Prompting;
using Microsoft.Extensions.Logging;

namespace GuidanceAssistant.Core.Asking;

public sealed partial class AskHandler(
    CorpusReadiness readiness,
    AnswerEngine engine,
    GuidanceCorpus corpus,
    PromptTemplate prompt,
    TimeProvider clock,
    ILogger<AskHandler> logger) : IQueryHandler<AskQuery, Result<AskResponse>>
{
    public async Task<Result<AskResponse>> HandleAsync(AskQuery query, CancellationToken ct)
    {
        if (await readiness.FindProblemAsync(ct) is { } problem)
            return Result.Failure<AskResponse>(AskErrors.CorpusNotReady(problem));

        DateOnly today = UkTaxYear.TodayInLondon(clock);
        AnswerOutcome outcome;
        try
        {
            outcome = await engine.AnswerAsync(query.Question, today, ct);
        }
        catch (ModelUnavailableException failure)
        {
            ModelUnavailable(logger, failure);
            return Result.Failure<AskResponse>(AskErrors.ModelUnavailable(failure.Message));
        }

        if (outcome.Kind == AnswerKind.Invalid)
            AnswerRejected(logger, outcome.Faults[0], outcome.Faults[^1], outcome.Usage.OutputTokenCount);

        AskMeta meta = new(prompt.Version, outcome.Model, corpus.Version, today);

        return outcome switch
        {
            { Kind: AnswerKind.Answered, Final: { } answer } => Answered(answer, meta),
            { Kind: AnswerKind.NotCovered } => Result.Success(new AskResponse(
                AskStatus.NotCovered,
                AskResponse.NotCoveredText,
                Confidence.None,
                Citations: [],
                Passages: [],
                FollowUp: null,
                meta)),
            _ => Result.Failure<AskResponse>(AskErrors.InvalidAnswer),
        };
    }

    private Result<AskResponse> Answered(ModelAnswer answer, AskMeta meta)
    {
        List<AskCitation> citations = [];
        foreach (ModelCitation citation in answer.Citations)
        {
            // An ingest of another corpus can start after readiness was asked and before the search.
            if (corpus.Find(citation.DocumentId) is not { Entry: { } source })
                return Result.Failure<AskResponse>(AskErrors.CorpusReplaced);

            citations.Add(new AskCitation(source.Id, source.Title, source.SourceUrl, citation.Quote));
        }

        return Result.Success(new AskResponse(
            AskStatus.Answered,
            answer.Answer,
            answer.Confidence,
            citations,
            Passages: [],
            FollowUp: null,
            meta));
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A question went unanswered because two replies were not accepted: {First}, then {Second}, {Tokens} tokens in all")]
    private static partial void AnswerRejected(ILogger logger, ReplyFault first, ReplyFault second, long? tokens);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A question went unanswered because a model is unavailable")]
    private static partial void ModelUnavailable(ILogger logger, Exception failure);
}
