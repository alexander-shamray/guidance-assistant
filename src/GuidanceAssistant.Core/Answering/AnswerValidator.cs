using GuidanceAssistant.Core.Retrieval;

namespace GuidanceAssistant.Core.Answering;

/// <summary>Checks what can be checked without another model: that each citation quotes what was retrieved.</summary>
public static class AnswerValidator
{
    /// <summary>
    /// How many faults are told at once. The prompt asks for five citations, and a reply with a hundred bad ones would
    /// otherwise come back to the model longer than it was.
    /// </summary>
    public const int MostFaults = 10;

    private const int QuoteLengthInMessage = 60;

    /// <returns>What is wrong, in words the model can act on, and nothing when the answer stands.</returns>
    public static IReadOnlyList<string> Validate(ModelAnswer answer, IReadOnlyList<RetrievedChunk> chunks) =>
        answer.Covered ? [.. FaultsOfAnswer(answer, chunks).Take(MostFaults)] : [.. FaultsOfRefusal(answer)];

    /// <summary>The longest list of faults that a reply over these passages can have.</summary>
    public static IReadOnlyList<string> MostFaultsOver(IReadOnlyList<RetrievedChunk> chunks)
    {
        ModelCitation invented = new(
            LongestId(chunks),
            new string('?', QuoteLengthInMessage));
        ModelAnswer worst = new(true, "An answer.", Confidence.High, [.. Enumerable.Repeat(invented, MostFaults)]);
        return Validate(worst, chunks);
    }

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
            {
                // One character more than the longest real id, so that what is left of an invented one is never real.
                string id = Start(citation.DocumentId, LongestId(chunks).Length + 1);
                yield return $"No passage has the id '{id}'.";
            }
            else if (!cited.Any(chunk => QuoteMatcher.Contains(chunk.Text, citation.Quote)))
            {
                string quote = Start(citation.Quote, QuoteLengthInMessage);
                yield return $"This quote is in no passage with the id '{citation.DocumentId}': \"{quote}\".";
            }
        }
    }

    private static IEnumerable<string> FaultsOfRefusal(ModelAnswer answer)
    {
        if (answer.Citations.Count > 0)
            yield return "`covered` is false and `citations` is not empty.";

        if (answer.Confidence != Confidence.None)
            yield return "`covered` is false and `confidence` is not \"none\".";
    }

    private static string LongestId(IReadOnlyList<RetrievedChunk> chunks) =>
        chunks.Select(chunk => chunk.DocumentId).MaxBy(id => id.Length) ?? "";

    private static string Start(string text, int length) => text.Length <= length ? text : text[..length];
}
