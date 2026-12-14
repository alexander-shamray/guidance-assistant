using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class ChunkRecordTests
{
    [Theory]
    [InlineData("qwen3-embedding-0.6b", "chunks_qwen3_embedding_0_6b")]
    [InlineData("text-embedding-3-small", "chunks_text_embedding_3_small")]
    [InlineData("Org/Model:v1]; DROP", "chunks_org_model_v1___drop")]
    public void A_collection_is_named_after_its_model(string model, string name) =>
        ChunkRecord.CollectionName(model).ShouldBe(name);
}
