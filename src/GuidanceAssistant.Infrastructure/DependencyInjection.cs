using System.ClientModel;
using CommunityToolkit.VectorData.SqlServer;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Core.Models;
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
            .ValidateDataAnnotations();
        services
            .AddOptions<EmbeddingModelOptions>()
            .Bind(configuration.GetSection(EmbeddingModelOptions.Section))
            .ValidateDataAnnotations();

        services.AddSingleton<VectorStoreCollection<string, ChunkRecord>>(provider =>
        {
            EmbeddingModelOptions model = provider.GetRequiredService<IOptions<EmbeddingModelOptions>>().Value;
            return new SqlServerCollection<string, ChunkRecord>(
                connection,
                ChunkRecord.CollectionName(model.Model, model.Dimensions),
                new SqlServerCollectionOptions { Definition = ChunkRecord.Definition(model.Dimensions) });
        });

        services.AddSingleton(provider =>
        {
            ChatModelOptions model = provider.GetRequiredService<IOptions<ChatModelOptions>>().Value;
            return Client(model.Endpoint!, model.ApiKey).GetChatClient(model.Model).AsIChatClient();
        });
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(provider =>
        {
            EmbeddingModelOptions model = provider.GetRequiredService<IOptions<EmbeddingModelOptions>>().Value;
            return new SizedEmbeddingGenerator(
                Client(model.Endpoint!, model.ApiKey)
                    .GetEmbeddingClient(model.Model)
                    .AsIEmbeddingGenerator(model.Dimensions),
                model.Dimensions);
        });

        return services;
    }

    private static OpenAIClient Client(Uri endpoint, string key) =>
        new(new ApiKeyCredential(key), new OpenAIClientOptions { Endpoint = endpoint });
}
