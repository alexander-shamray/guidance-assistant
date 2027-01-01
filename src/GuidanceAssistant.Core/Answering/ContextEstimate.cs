using GuidanceAssistant.Core.Asking;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Core.Answering;

/// <summary>How much of a model's context the longest exchange takes, before any question is asked.</summary>
public static class ContextEstimate
{
    /// <summary>
    /// How many characters of guidance a token holds at the least. The longest passages have more than four in the
    /// tokenizers of Qwen and OpenAI. A table of figures can have under three, and it is too short to weigh much.
    /// </summary>
    private const int CharactersPerToken = 3;

    /// <summary>The first reply, its copy in the repair round, and the second reply.</summary>
    private const int Replies = 3;

    private static readonly DateOnly LongDate = new(2026, 9, 30);

    /// <summary>In tokens, and rather too many than too few, for what the corpus and the settings allow.</summary>
    public static int Tokens(
        CorpusChunks corpus,
        PromptTemplate prompt,
        RetrievalOptions retrieval,
        AnswerOptions answers)
    {
        IReadOnlyList<RetrievedChunk> passages = GuidanceRetriever.Longest(corpus, retrieval);

        // Some servers put the schema of the reply into the prompt.
        int schema = AIJsonUtilities
            .CreateJsonSchema(typeof(ModelAnswer), serializerOptions: AnswerJson.Options)
            .GetRawText().Length;
        int characters = schema
            + prompt.Render(question: "", passages, LongDate).Sum(message => message.Text.Length)
            + prompt.RenderRepair(AnswerValidator.MostFaultsOver(passages)).Text.Length;

        return (characters / CharactersPerToken) + 1
            + AskQueryValidator.MostBytes
            + (Replies * answers.MaxOutputTokens);
    }
}
