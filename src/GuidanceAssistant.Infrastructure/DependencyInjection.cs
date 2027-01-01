using System.ClientModel;
using System.ClientModel.Primitives;
using CommunityToolkit.VectorData.SqlServer;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
using GuidanceAssistant.Core.Prompting;
using GuidanceAssistant.Core.Retrieval;
using GuidanceAssistant.Infrastructure.Models;
using GuidanceAssistant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.VectorData;
using OpenAI;

namespace GuidanceAssistant.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the database, the vector store and the models, and connects to none of them.</summary>
    public static IServiceCollection AddGuidanceInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        string connection = configuration.GetConnectionString(GuidanceDbContext.ConnectionName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{GuidanceDbContext.ConnectionName} is not set.");

        services.AddDbContext<GuidanceDbContext>(options => options.UseSqlServer(connection));
        services.AddScoped<IIngestLog, IngestLog>();
        services.AddScoped<Ingestor>();

        services
            .AddOptions<ChatModelOptions>()
            .Bind(configuration.GetSection(ChatModelOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services
            .AddOptions<EmbeddingModelOptions>()
            .Bind(configuration.GetSection(EmbeddingModelOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(provider => Collection<ChunkRecord>(
            provider,
            connection,
            ChunkRecord.CollectionName,
            ChunkRecord.Definition));
        services.AddSingleton(provider => Collection<SentenceRecord>(
            provider,
            connection,
            SentenceRecord.CollectionName,
            SentenceRecord.Definition));

        services.AddSingleton(provider =>
        {
            ChatModelOptions model = provider.GetRequiredService<IOptions<ChatModelOptions>>().Value;
            return (IChatClient)new TranslatingChatClient(
                Client(model.Endpoint!, model.ApiKey, model.TimeoutSeconds).GetChatClient(model.Model).AsIChatClient());
        });
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(provider =>
        {
            EmbeddingModelOptions model = provider.GetRequiredService<IOptions<EmbeddingModelOptions>>().Value;
            IEmbeddingGenerator<string, Embedding<float>> client =
                Client(model.Endpoint!, model.ApiKey, model.TimeoutSeconds)
                .GetEmbeddingClient(model.Model)
                .AsIEmbeddingGenerator(model.Dimensions);
            return new SizedEmbeddingGenerator(new TranslatingEmbeddingGenerator(client), model.Dimensions);
        });

        return services;
    }

    /// <summary>Registers what answers a question, over the corpus and the prompts in a directory.</summary>
    /// <param name="contentDirectory">Holds <c>data/corpus</c> and <c>prompts</c>.</param>
    public static IServiceCollection AddAnswering(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentDirectory)
    {
        services
            .AddOptions<RetrievalOptions>()
            .Bind(configuration.GetSection(RetrievalOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services
            .AddOptions<AnswerOptions>()
            .Bind(configuration.GetSection(AnswerOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(GuidanceCorpus.Load(Path.Combine(contentDirectory, "data", "corpus")));
        services.AddSingleton(provider => CorpusChunks.Of(provider.GetRequiredService<GuidanceCorpus>()));
        services.AddSingleton(provider => PromptTemplate.Load(
            Path.Combine(contentDirectory, "prompts"),
            provider.GetRequiredService<IOptions<AnswerOptions>>().Value.PromptVersion));
        services.AddSingleton<IValidateOptions<ChatModelOptions>, ContextWindowCheck>();
        services.AddSingleton<GuidanceRetriever>();
        services.AddSingleton<AnswerEngine>();
        services.AddScoped<CorpusReadiness>();
        services.AddSingleton<RememberedReadiness>();

        return services;
    }

    private static VectorStoreCollection<string, TRecord> Collection<TRecord>(
        IServiceProvider provider,
        string connection,
        Func<string, int, string> name,
        Func<int, VectorStoreCollectionDefinition> definition)
        where TRecord : class
    {
        EmbeddingModelOptions model = provider.GetRequiredService<IOptions<EmbeddingModelOptions>>().Value;
        return new SqlServerCollection<string, TRecord>(
            connection,
            name(model.Model, model.Dimensions),
            new SqlServerCollectionOptions { Definition = definition(model.Dimensions) });
    }

    // One retry: the caller waits a minute by default, and a model can need a third of it for one answer.
    private static OpenAIClient Client(Uri endpoint, string key, int timeoutSeconds) => new(
        new ApiKeyCredential(key),
        new OpenAIClientOptions
        {
            Endpoint = endpoint,
            NetworkTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            RetryPolicy = new ClientRetryPolicy(maxRetries: 1),
        });
}
