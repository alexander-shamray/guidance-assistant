using Common.Application;
using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Asking;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.UnitTests.Answering;
using GuidanceAssistant.UnitTests.Ingestion;
using GuidanceAssistant.UnitTests.Retrieval;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.UnitTests.Asking;

public sealed class AskHandlerTests
{
    private sealed class KeptLog : ILogger<AskHandler>
    {
        public List<(LogLevel Level, Exception? Failure)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, exception));
    }

    /// <summary>The caller gets the message alone, so the log is where the cause can be found.</summary>
    [Fact]
    public async Task A_model_that_is_unavailable_is_logged_with_its_cause()
    {
        ModelUnavailableException failure = new("The model is off.", new HttpRequestException("Refused."));
        using FixedEmbeddingGenerator model = new(_ => throw failure);
        using ScriptedChatClient chat = new();
        using InMemoryCollection<string, ChunkRecord> chunks =
            new("chunks", new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(2) });
        using InMemoryCollection<string, SentenceRecord> sentences = await SentenceStore.OfAsync();
        CorpusChunks expected = new([], "expected");
        PromptTemplate prompt = PromptTemplate.Load(RepositoryRoot.Combine("prompts"), "answer.v2");
        KeptLog log = new();
        AskHandler handler = new(
            new CorpusReadiness(new ScriptedIngestLog(() => "expected"), chunks, expected),
            new AnswerEngine(
                new GuidanceRetriever(chunks, sentences, expected, model, Options.Create(new RetrievalOptions())),
                prompt,
                chat,
                Options.Create(new AnswerOptions()),
                NullLogger<AnswerEngine>.Instance),
            GuidanceCorpus.Load(RepositoryRoot.Combine("data", "corpus")),
            prompt,
            TimeProvider.System,
            log);

        Result<AskResponse> result =
            await handler.HandleAsync(new AskQuery("When is VAT due?"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        log.Entries.ShouldBe([(LogLevel.Warning, failure)]);
    }
}
