using GuidanceAssistant.Infrastructure.GovUk;
using GuidanceAssistant.Ingestion;

if (args is not ["fetch"])
{
    await Console.Error.WriteLineAsync("Usage, from the root of the repository: fetch");
    return 2;
}

using CancellationTokenSource stop = new();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stop.Cancel();
};

using HttpClient http = GovUkClient.CreateHttp(GovUkClient.Site);
GovUkClient client = new(http, TimeProvider.System);
int count = await FetchCommand.RunAsync(client, "data/sources.json", "data/corpus", stop.Token);
Console.WriteLine($"data/corpus holds {count} documents.");
return 0;
