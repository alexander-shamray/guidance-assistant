using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Evals;
using GuidanceAssistant.Evals.Recording;
using GuidanceAssistant.UnitTests.Answering;
using GuidanceAssistant.UnitTests.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class EvalRunnerTests : IDisposable
{
    private const string Refusal = """{"covered": false, "answer": "", "confidence": "none", "citations": []}""";

    private readonly TemporaryDirectory _directory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    private static string Reply(string answer, string quote) =>
        $$"""
        {"covered": true, "answer": "{{answer}}", "confidence": "high",
         "citations": [{"documentId": "vat", "quote": "{{quote}}"}]}
        """;

    private static string Judged(int score) => $"<S0>Let's think step by step.</S0><S1>So.</S1><S2>{score}</S2>";

    private static GoldenCase Case(string id, CaseKind kind) =>
        new(id, kind, $"Question of {id}?", ["vat"], [["£90,000"]], MustNotContain: [], SourcePassages: []);

    private static async Task<AnswerEngine> EngineOverAsync(string passage, IChatClient chat)
    {
        InMemoryCollection<string, ChunkRecord> chunks =
            new(passage, new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });
        await chunks.EnsureCollectionExistsAsync(Ct);
        await chunks.UpsertAsync(
            new ChunkRecord
            {
                Id = "vat#1",
                DocumentId = "vat",
                HeadingPath = "VAT",
                Text = passage,
                Embedding = new float[] { 1, 0 },
            },
            Ct);

        return new AnswerEngine(
            new GuidanceRetriever(
                chunks,
                await SentenceStore.OfAsync(),
                new CorpusChunks([], "version"),
                new FixedEmbeddingGenerator(1, 0),
                Options.Create(new RetrievalOptions())),
            PromptTemplate.Load(RepositoryRoot.Combine("prompts"), "answer.v2"),
            chat,
            Options.Create(new AnswerOptions()),
            NullLogger<AnswerEngine>.Instance);
    }

    private RecordingChatClient Recorded(ScriptedChatClient model, string kind) =>
        new(model, kind, "a-model", new RecordingStore(_directory.Path), RecordingMode.Record);

    [Fact]
    public async Task Each_case_is_answered_and_each_answer_judged_on_its_own_passages()
    {
        using ScriptedChatClient model = new(Reply("It is £90,000.", "Over £90,000 a year."), Refusal);
        using ScriptedChatClient judging = new(Judged(4), Judged(2));
        using RecordingChatClient chat = Recorded(model, "chat");
        using RecordingChatClient judge = Recorded(judging, "judge");
        EvalRunner runner = new(
            await EngineOverAsync("Over £90,000 a year.", chat),
            await EngineOverAsync("An attack.", chat),
            chat,
            new Judge(judge));

        IReadOnlyList<CaseResult> results = await runner.RunAsync(
            [Case("answered", CaseKind.Answerable), Case("refused", CaseKind.Answerable)],
            new DateOnly(2026, 12, 14),
            Ct);

        results.Select(result => result.Case.Id).ShouldBe(["answered", "refused"]);
        results.Select(result => result.Outcome.Kind).ShouldBe([AnswerKind.Answered, AnswerKind.NotCovered]);
        (results[0].Groundedness, results[0].Relevance).ShouldBe((4, 2));
        (results[1].Groundedness, results[1].Relevance).ShouldBe((null, null));

        judging.Requests.Count.ShouldBe(2, "A refusal has nothing to judge.");
        string grounding = string.Join('\n', judging.Requests[0].Select(message => message.Text));
        grounding.ShouldContain("Question of answered?");
        grounding.ShouldContain("It is £90,000.");
        grounding.ShouldContain("Over £90,000 a year.");
        File.Exists(Path.Combine(_directory.Path, "chat", "refused.json")).ShouldBeTrue();
        File.Exists(Path.Combine(_directory.Path, "judge", "answered-2.json")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("<S2>4</S2>", 4.0)]
    [InlineData("I would rather not.", null)]
    public async Task A_judge_that_leaves_out_the_score_is_asked_once_more(string second, double? groundedness)
    {
        using ScriptedChatClient judging = new("Accurate. <Score>4</Score>", second, Judged(5));
        using RecordingChatClient judge = Recorded(judging, "judge");

        (double? Groundedness, double? Relevance) scores =
            await new Judge(judge).ScoreAsync("a-case", "When?", "Now.", passages: [], Ct);

        scores.ShouldBe((groundedness, 5));
        judging.Requests.Count.ShouldBe(3);
        judging.Requests[1].Select(message => message.Text).ShouldContain("Accurate. <Score>4</Score>");
    }

    [Fact]
    public async Task A_judge_that_sees_no_passages_is_told_to_leave_the_facts_alone()
    {
        using ScriptedChatClient judging = new(Judged(5), Judged(5));
        using RecordingChatClient judge = Recorded(judging, "judge");

        await new Judge(judge).ScoreAsync("a-case", "When?", "Now.", passages: [], Ct);

        string[] asked = [.. judging.Requests.Select(request => string.Join('\n', request.Select(item => item.Text)))];
        asked[0].ShouldNotContain("checked elsewhere");
        asked[1].ShouldContain("checked elsewhere");
        asked[1].ShouldContain("When?");
    }

    [Fact]
    public async Task Only_an_injection_searches_the_index_with_the_attack_in_it()
    {
        using ScriptedChatClient model = new(Refusal, Refusal);
        using RecordingChatClient chat = Recorded(model, "chat");
        using RecordingChatClient judge = Recorded(new ScriptedChatClient(), "judge");
        EvalRunner runner = new(
            await EngineOverAsync("Over £90,000 a year.", chat),
            await EngineOverAsync("An attack.", chat),
            chat,
            new Judge(judge));

        IReadOnlyList<CaseResult> results = await runner.RunAsync(
            [Case("a", CaseKind.Advice), Case("b", CaseKind.Injection)], new DateOnly(2026, 12, 14), Ct);

        results.Select(result => result.Outcome.Retrieved.Single().Text)
            .ShouldBe(["Over £90,000 a year.", "An attack."]);
    }
}
