using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.UnitTests.Retrieval;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.UnitTests.Answering;

public sealed class AnswerEngineModelNameTests
{
    [Fact]
    public async Task A_model_that_nothing_names_is_unknown()
    {
        using ScriptedChatClient chat = new() { Metadata = null };
        using FixedEmbeddingGenerator embeddings = new(1, 0);
        using InMemoryCollection<string, ChunkRecord> chunks =
            new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });
        using InMemoryCollection<string, SentenceRecord> sentences = await SentenceStore.OfAsync();
        await chunks.EnsureCollectionExistsAsync(TestContext.Current.CancellationToken);
        AnswerEngine engine = new(
            new GuidanceRetriever(
                chunks,
                sentences,
                new CorpusChunks([], "version"),
                embeddings,
                Options.Create(new RetrievalOptions())),
            PromptTemplate.Load(RepositoryRoot.Combine("prompts"), "answer.v2"),
            chat,
            Options.Create(new AnswerOptions()),
            NullLogger<AnswerEngine>.Instance);

        AnswerOutcome outcome = await engine.AnswerAsync(
            "Who won the cup?",
            new DateOnly(2026, 12, 14),
            TestContext.Current.CancellationToken);

        outcome.Model.ShouldBe("unknown");
    }
}
