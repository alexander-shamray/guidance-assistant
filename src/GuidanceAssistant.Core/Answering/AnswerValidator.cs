using GuidanceAssistant.Core.Retrieval;

namespace GuidanceAssistant.Core.Answering;

/// <summary>Checks what can be checked without another model: that each citation quotes what was retrieved.</summary>
public static class AnswerValidator
{
    private const int QuoteLengthInMessage = 60;

    /// <returns>What is wrong, in words the model can act on, and nothing when the answer stands.</returns>
    public static IReadOnlyList<string> Validate(ModelAnswer answer, IReadOnlyList<RetrievedChunk> chunks) =>
        answer.Covered ? [.. FaultsOfAnswer(answer, chunks)] : [.. FaultsOfRefusal(answer)];

    private static IEnumerable<string> FaultsOfAnswer(ModelAnswer answer, IReadOnlyList<RetrievedChunk> chunks)
    {
        if (string.IsNullOrWhiteSpace(answer.Answer))
            yield return "`covered` is true and `answer` is empty.";

        if (answer.Confidence == Confidence.None)
            yield return "`covered` is true and `confidence` is \"none\".";

        if (answer.Citations.Count == 0)
            yield return "`covered` is true and `citations` is empty.";

        // The serializer refuses a null field and lets a null in a list through.
        foreach (ModelCitation? citation in answer.Citations)
        {
            if (citation is null)
            {
                yield return "`citations` holds a null.";
                continue;
            }

            List<RetrievedChunk> cited = [.. chunks.Where(chunk => chunk.DocumentId == citation.DocumentId)];
            if (cited.Count == 0)
                yield return $"No passage has the id '{citation.DocumentId}'.";
            else if (!cited.Any(chunk => QuoteMatcher.Contains(chunk.Text, citation.Quote)))
                yield return $"This quote is in no passage with the id '{citation.DocumentId}': \"{Start(citation.Quote)}\".";
        }
    }

    private static IEnumerable<string> FaultsOfRefusal(ModelAnswer answer)
    {
        if (answer.Citations.Count > 0)
            yield return "`covered` is false and `citations` is not empty.";

        if (answer.Confidence != Confidence.None)
            yield return "`covered` is false and `confidence` is not \"none\".";
    }

    private static string Start(string quote) =>
        quote.Length <= QuoteLengthInMessage ? quote : quote[..QuoteLengthInMessage];
}
