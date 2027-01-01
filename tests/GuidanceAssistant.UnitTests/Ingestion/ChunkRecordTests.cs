using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class ChunkRecordTests
{
    [Theory]
    [InlineData("qwen3-embedding-0.6b", "^chunks_qwen3_embedding_0_6b_1024_[0-9a-f]{8}$")]
    [InlineData("Org/Model:v1]; DROP", "^chunks_org_model_v1___drop_1024_[0-9a-f]{8}$")]
    public void A_collection_is_named_after_its_model(string model, string name) =>
        ChunkRecord.CollectionName(model, 1024).ShouldMatch(name);

    [Fact]
    public void Two_models_never_share_a_collection() =>
        ChunkRecord.CollectionName("bge-m3", 1024).ShouldNotBe(ChunkRecord.CollectionName("bge_m3", 1024));

    [Fact]
    public void Two_sizes_of_one_model_never_share_a_collection() =>
        ChunkRecord.CollectionName("bge-m3", 1024).ShouldNotBe(ChunkRecord.CollectionName("bge-m3", 512));

    [Fact]
    public void Chunks_and_sentences_never_share_a_collection() =>
        ChunkRecord.CollectionName("bge-m3", 1024).ShouldNotBe(SentenceRecord.CollectionName("bge-m3", 1024));

    [Fact]
    public void A_long_model_name_still_fits_the_name_of_a_table() =>
        SentenceRecord.CollectionName(new string('m', 500), 1024).Length.ShouldBeLessThanOrEqualTo(128);
}
