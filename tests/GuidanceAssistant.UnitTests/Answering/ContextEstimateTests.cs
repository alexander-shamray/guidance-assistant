using System.Globalization;
using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Answering;

public sealed class ContextEstimateTests : IDisposable
{
    private const string Template = """
        # system

        {{today}} {{taxYear}}

        # user

        {{documents}} {{question}}

        # repair

        {{errors}}
        """;

    private static readonly CorpusChunks Empty = new([], "version");

    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    private int Estimate(string template, CorpusChunks corpus, RetrievalOptions retrieval, int reply = 1000)
    {
        File.WriteAllText(Path.Combine(_directory.Path, "answer.v7.md"), template);
        return ContextEstimate.Tokens(
            corpus,
            PromptTemplate.Load(_directory.Path, "answer.v7"),
            retrieval,
            new AnswerOptions { MaxOutputTokens = reply });
    }

    private static CorpusChunks Passages(int count) => new(
        [.. Enumerable.Range(0, count).Select(n => new GuidanceChunk($"{n}", "doc", "Title", new string('x', 3000)))],
        "version");

    [Fact]
    public void It_holds_the_longest_question_the_schema_and_a_reply_three_times()
    {
        int schema = AIJsonUtilities
            .CreateJsonSchema(typeof(ModelAnswer), serializerOptions: AnswerJson.Options)
            .GetRawText().Length / 3;

        // What is left is the template above and ten faults.
        Estimate(Template, Empty, new()).ShouldBeInRange(2000 + 3000 + schema, 2000 + 3000 + schema + 200);
    }

    [Fact]
    public void A_longer_reply_counts_three_times() =>
        Estimate(Template, Empty, new(), reply: 1001).ShouldBe(Estimate(Template, Empty, new()) + 3);

    [Theory]
    [InlineData("{{today}}")]
    [InlineData("{{question}}")]
    [InlineData("{{errors}}")]
    public void Every_section_of_the_prompt_counts(string placeholder)
    {
        string longer = Template.Replace(placeholder, new string('x', 300) + placeholder);

        Estimate(longer, Empty, new()).ShouldBe(Estimate(Template, Empty, new()) + 100);
    }

    [Theory]
    [InlineData(2, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(1, 0, 1)]
    public void Every_way_a_passage_comes_in_counts(int nearest, int sentences, int dated)
    {
        RetrievalOptions one = new() { TopK = 1, SentenceTopK = 0, DatedSentenceTopK = 0, NeighbourLength = 0 };
        RetrievalOptions two = new()
        {
            TopK = nearest,
            SentenceTopK = sentences,
            DatedSentenceTopK = dated,
            NeighbourLength = 0,
        };

        // A passage of 3,000 characters and its wrapper.
        (Estimate(Template, Passages(3), two) - Estimate(Template, Passages(3), one)).ShouldBeInRange(1000, 1030);
    }

    [Fact]
    public void The_containers_give_Ollama_what_the_service_needs_and_tell_the_service_the_same()
    {
        string compose = File.ReadAllText(RepositoryRoot.Combine("deploy", "docker-compose.yml"));
        int needed = ContextEstimate.Tokens(
            CorpusChunks.Of(GuidanceCorpus.Load(RepositoryRoot.Combine("data", "corpus"))),
            PromptTemplate.Load(RepositoryRoot.Combine("prompts"), new AnswerOptions().PromptVersion),
            new RetrievalOptions(),
            new AnswerOptions());

        int served = Default("OLLAMA_CONTEXT_LENGTH");

        served.ShouldBeGreaterThanOrEqualTo(needed);
        Default("Models__Chat__ContextTokens").ShouldBe(served);

        int Default(string name) =>
            int.Parse(
                Regex.Match(compose, $@"{name}: ""\$\{{CHAT_CONTEXT_TOKENS:-(\d+)\}}""").Groups[1].Value,
                CultureInfo.InvariantCulture);
    }
}
