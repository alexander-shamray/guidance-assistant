using System.Text.Json;
using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.UnitTests.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.UnitTests.Answering;

public sealed class AnswerEngineTests : IAsyncLifetime
{
    private const string Passage = "You must register if turnover goes over £90,000.";

    private static readonly string Valid = Reply(new(
        true,
        "Once it goes over £90,000.",
        Confidence.High,
        [new ModelCitation("vat/when", Passage)]));

    private static readonly string Invented = Reply(new(
        true,
        "Once it goes over £85,000.",
        Confidence.High,
        [new ModelCitation("vat/when", "You must register if turnover goes over £85,000.")]));

    private static readonly DateOnly Date = new(2026, 12, 14);

    private readonly FixedEmbeddingGenerator _embeddings = new(1, 0);
    private readonly InMemoryCollection<string, ChunkRecord> _chunks =
        new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });

    private InMemoryCollection<string, SentenceRecord> _sentences = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _sentences = await SentenceStore.OfAsync();
        await _chunks.EnsureCollectionExistsAsync(Ct);
        await _chunks.UpsertAsync(
            new ChunkRecord
            {
                Id = "vat/when#1",
                DocumentId = "vat/when",
                HeadingPath = "Register for VAT: When",
                Text = Passage,
                Embedding = new float[] { 1, 0 },
            },
            Ct);
    }

    public ValueTask DisposeAsync()
    {
        _embeddings.Dispose();
        _chunks.Dispose();
        _sentences.Dispose();
        return ValueTask.CompletedTask;
    }

    private static string Reply(ModelAnswer answer) => JsonSerializer.Serialize(answer, AnswerJson.Options);

    private AnswerEngine Engine(IChatClient chat, double maxDistance = 0.5) => new(
        new GuidanceRetriever(
            _chunks,
            _sentences,
            new CorpusChunks([], "version"),
            _embeddings,
            Options.Create(new RetrievalOptions { MaxDistance = maxDistance })),
        PromptTemplate.Load(RepositoryRoot.Combine("prompts"), "answer.v2"),
        chat,
        Options.Create(new AnswerOptions { MaxOutputTokens = 321 }),
        NullLogger<AnswerEngine>.Instance);

    [Fact]
    public async Task A_valid_reply_is_answered_in_one_call()
    {
        using ScriptedChatClient chat = new(Valid);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("When do I register?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.Answered);
        outcome.Final.ShouldNotBeNull().Answer.ShouldBe("Once it goes over £90,000.");
        outcome.First.ShouldBe(outcome.Final);
        outcome.FirstErrors.ShouldBeEmpty();
        outcome.Faults.ShouldBeEmpty();
        outcome.Retrieved.Single().DocumentId.ShouldBe("vat/when");
        outcome.Model.ShouldBe("scripted-model");
        chat.Requests.Count.ShouldBe(1);
        chat.Requests[0][0].Text.ShouldContain("14 December 2026");
        chat.Requests[0][1].Text.ShouldContain(Passage);
        chat.Options.ShouldNotBeNull().Temperature.ShouldBe(0);
        chat.Options.MaxOutputTokens.ShouldBe(321);
        chat.Options.ResponseFormat.ShouldBeOfType<ChatResponseFormatJson>().Schema.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_invalid_reply_is_repaired_once()
    {
        using ScriptedChatClient chat = new(Invented, Valid);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("When do I register?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.Answered);
        outcome.Final.ShouldNotBeNull().Answer.ShouldBe("Once it goes over £90,000.");
        outcome.First.ShouldNotBeNull().Answer.ShouldBe("Once it goes over £85,000.");
        outcome.FirstErrors.ShouldHaveSingleItem().ShouldContain("£85,000");
        outcome.Faults.ShouldBe([ReplyFault.FailedCheck]);
        outcome.Usage.InputTokenCount.ShouldBe(200);
        outcome.Usage.OutputTokenCount.ShouldBe(20);
        chat.Requests.Count.ShouldBe(2);
        chat.Requests[1].Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User]);
        chat.Requests[1][2].Text.ShouldBe(Invented);
        chat.Requests[1][3].Text.ShouldContain(outcome.FirstErrors[0]);
    }

    [Fact]
    public async Task Two_invalid_replies_end_as_Invalid()
    {
        using ScriptedChatClient chat = new(Invented, Invented, Valid);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("When do I register?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.Invalid);
        outcome.Final.ShouldBeNull();
        outcome.First.ShouldNotBeNull();
        chat.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("I am sorry, I cannot say.")]
    [InlineData("{\"covered\":true,\"answer\":\"cut sho")]
    [InlineData("")]
    public async Task A_reply_that_is_not_JSON_is_repaired_once(string reply)
    {
        using ScriptedChatClient chat = new(reply, Valid);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("When do I register?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.Answered);
        outcome.First.ShouldBeNull();
        outcome.FirstErrors.ShouldBe(["The reply was not valid JSON for the schema."]);
        outcome.Faults.ShouldBe([ReplyFault.NotJson]);
    }

    [Fact]
    public async Task A_reply_cut_by_the_limit_is_asked_for_again_shorter()
    {
        using ScriptedChatClient chat = new($"{Valid[..40]}{ScriptedChatClient.Cut}", Invented);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("When do I register?", Date, Ct);

        outcome.FirstErrors.ShouldHaveSingleItem().ShouldContain("shorter");
        chat.Requests[1][3].Text.ShouldContain(outcome.FirstErrors[0]);
        outcome.Faults.ShouldBe([ReplyFault.CutOff, ReplyFault.FailedCheck]);
    }

    [Fact]
    public async Task No_relevant_chunk_is_NotCovered_without_a_call()
    {
        using ScriptedChatClient chat = new();
        await _chunks.DeleteAsync("vat/when#1", Ct);

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("Who won the cup?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.NotCovered);
        outcome.First.ShouldBeNull();
        outcome.Final.ShouldBeNull();
        outcome.Retrieved.ShouldBeEmpty();
        outcome.Model.ShouldBe("configured-model");
        chat.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_reply_with_covered_false_is_NotCovered()
    {
        using ScriptedChatClient chat = new(Reply(new(false, "", Confidence.None, [])));

        AnswerOutcome outcome = await Engine(chat).AnswerAsync("Who won the cup?", Date, Ct);

        outcome.Kind.ShouldBe(AnswerKind.NotCovered);
        outcome.Final.ShouldNotBeNull().Covered.ShouldBeFalse();
        chat.Requests.Count.ShouldBe(1);
    }
}
