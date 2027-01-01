using CommunityToolkit.VectorData.InMemory;
using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Retrieval;

internal static class SentenceStore
{
    public static async Task<InMemoryCollection<string, SentenceRecord>> OfAsync(params SentenceRecord[] sentences)
    {
        InMemoryCollection<string, SentenceRecord> store =
            new("sentences", new InMemoryCollectionOptions { Definition = SentenceRecord.Definition(2) });
        await store.EnsureCollectionExistsAsync(TestContext.Current.CancellationToken);
        await store.UpsertAsync(sentences, TestContext.Current.CancellationToken);
        return store;
    }
}
