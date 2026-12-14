using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;
using GuidanceAssistant.Infrastructure;
using GuidanceAssistant.Infrastructure.GovUk;
using GuidanceAssistant.Infrastructure.Persistence;
using GuidanceAssistant.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

const string Sources = "data/sources.json";
const string CorpusDirectory = "data/corpus";

using CancellationTokenSource stop = new();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stop.Cancel();
};

try
{
    switch (args)
    {
        case ["fetch"]:
            await FetchAsync(stop.Token);
            return 0;

        case ["ingest"]:
            await IngestAsync(stop.Token);
            return 0;

        default:
            await Console.Error.WriteLineAsync("Usage, from the root of the repository: fetch | ingest");
            return 2;
    }
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    await Console.Error.WriteLineAsync("Stopped. Run the same command again.");
    return 130;
}
catch (Exception e)
{
    // Every failure here is for the person who ran the command, and the message is written for them.
    await Console.Error.WriteLineAsync($"Failed: {e.Message}");
    return 1;
}

static async Task FetchAsync(CancellationToken ct)
{
    using HttpClient http = GovUkClient.CreateHttp(GovUkClient.Site);
    GovUkClient client = new(http, TimeProvider.System);
    int count = await FetchCommand.RunAsync(client, Sources, CorpusDirectory, ct);
    Console.WriteLine($"{CorpusDirectory} holds {count} documents.");
}

static async Task IngestAsync(CancellationToken ct)
{
    HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        // The settings stand beside the program, and the corpus stands under the directory it is run from.
        ContentRootPath = AppContext.BaseDirectory,
    });
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddGuidanceInfrastructure(builder.Configuration);
    using IHost host = builder.Build();
    await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

    GuidanceCorpus corpus = GuidanceCorpus.Load(CorpusDirectory);
    await scope.ServiceProvider.GetRequiredService<GuidanceDbContext>().Database.MigrateAsync(ct);
    IngestReport report = await scope.ServiceProvider.GetRequiredService<Ingestor>().IngestAsync(corpus, ct);
    Console.WriteLine(
        $"Corpus {corpus.Version}: embedded {report.Embedded}, unchanged {report.Unchanged}, deleted {report.Deleted}.");
}
