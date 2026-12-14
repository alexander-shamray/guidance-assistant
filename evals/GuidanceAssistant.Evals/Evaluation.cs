using System.Text.Json;
using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Evals.Recording;
using GuidanceAssistant.Infrastructure;
using GuidanceAssistant.Infrastructure.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GuidanceAssistant.Evals;

/// <summary>
/// Evaluates what is in a checkout: its corpus, its prompt, and the settings the service has in development. Only
/// the database is another, in memory.
/// </summary>
public sealed class Evaluation(string root)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Report> RunAsync(RecordingMode mode, CancellationToken ct)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .SetBasePath(Path.Combine(Path.GetFullPath(root), "src", "GuidanceAssistant.Api"))
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Development.json")
            .AddEnvironmentVariables()

            // Required to register the models, and never connected to.
            .AddInMemoryCollection([new("ConnectionStrings:Guidance", "Server=unused")])
            .Build();
        ChatModelOptions chatModel = Read<ChatModelOptions>(configuration, ChatModelOptions.Section);
        EmbeddingModelOptions embeddingModel = Read<EmbeddingModelOptions>(configuration, EmbeddingModelOptions.Section);
        IOptions<AnswerOptions> answers = Options.Create(Read<AnswerOptions>(configuration, AnswerOptions.Section));
        IOptions<RetrievalOptions> retrieval =
            Options.Create(Read<RetrievalOptions>(configuration, RetrievalOptions.Section));

        await using ServiceProvider models =
            new ServiceCollection().AddGuidanceInfrastructure(configuration).BuildServiceProvider();
        bool calls = mode != RecordingMode.Replay;
        IChatClient? chatClient = calls ? models.GetRequiredService<IChatClient>() : null;
        RecordingStore store = new(Path.Combine(root, "evals", "recordings"));
        using RecordingChatClient chat = new(chatClient, "chat", chatModel.Model, store, mode);
        using RecordingChatClient judge = new(chatClient, "judge", chatModel.Model, store, mode);
        using RecordingEmbeddingGenerator embeddings = new(
            calls ? models.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>() : null,
            $"{embeddingModel.Model}/{embeddingModel.Dimensions}",
            store,
            mode);

        GuidanceCorpus corpus = GuidanceCorpus.Load(Path.Combine(root, "data", "corpus"));
        GuidanceCorpus invented = GuidanceCorpus.Load(Path.Combine(root, "evals", "adversarial"));
        PromptTemplate prompt = PromptTemplate.Load(Path.Combine(root, "prompts"), answers.Value.PromptVersion);
        IReadOnlyList<GoldenCase> cases = GoldenSet.Load(Path.Combine(root, "evals", "golden-set.json"));
        EvalSettings settings = ReadFile<EvalSettings>("settings.json");

        EvalRunner runner = new(
            await EngineOverAsync(corpus),
            await EngineOverAsync(GuidanceCorpus.Merge(corpus, invented)),
            chat,
            new Judge(judge));
        IReadOnlyList<CaseResult> results =
            await runner.RunAsync(cases.Where(item => !item.Pending), settings.AsOf, ct);

        // Only now, when the run is whole, is it known which recordings nothing needs any more.
        if (calls)
            store.Save();

        return Report.Of(
            new ReportSubject(settings.AsOf, prompt.Version, chatModel.Model, corpus.Version),
            results,
            cases.Count(item => item.Pending),
            ReadFile<Dictionary<string, double>>("thresholds.json"));

        async Task<AnswerEngine> EngineOverAsync(GuidanceCorpus documents)
        {
            InMemoryCollection<string, ChunkRecord> chunks = new(
                documents.Version,
                new InMemoryCollectionOptions { Definition = ChunkRecord.Definition(embeddingModel.Dimensions) });
            await new Ingestor(chunks, embeddings, new NoIngestLog()).IngestAsync(documents, ct);

            return new AnswerEngine(new GuidanceRetriever(chunks, embeddings, retrieval), prompt, chat, answers);
        }
    }

    /// <summary>The cases nobody has checked yet, whose scores therefore mean nothing.</summary>
    public IReadOnlyList<string> Unreviewed() =>
    [
        .. GoldenSet.Load(Path.Combine(root, "evals", "golden-set.json"))
            .Where(item => !item.Reviewed)
            .Select(item => item.Id),
    ];

    private static T Read<T>(IConfiguration configuration, string section)
        where T : new() => configuration.GetSection(section).Get<T>() ?? new T();

    private T ReadFile<T>(string name)
    {
        string path = Path.Combine(root, "evals", name);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException($"{path} is empty.");
    }

    private sealed record EvalSettings(DateOnly AsOf);

    /// <summary>For a collection that one run fills and nobody else sees.</summary>
    private sealed class NoIngestLog : IIngestLog, IIngestLock
    {
        public Task<IIngestLock> LockAsync(string collection, CancellationToken ct) => Task.FromResult<IIngestLock>(this);

        public Task<int> StartedAsync(string collection, string version, CancellationToken ct) => Task.FromResult(0);

        public Task CompletedAsync(int run, CancellationToken ct) => Task.CompletedTask;

        public Task<string?> ReadyVersionAsync(string collection, CancellationToken ct) => Task.FromResult<string?>(null);

        public Task EnsureHeldAsync(CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
