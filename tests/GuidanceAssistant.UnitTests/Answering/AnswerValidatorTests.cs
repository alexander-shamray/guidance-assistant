using System.Text.Json;
using GuidanceAssistant.Core.Answering;
using GuidanceAssistant.Core.Retrieval;

namespace GuidanceAssistant.UnitTests.Answering;

public sealed class AnswerValidatorTests
{
    private static readonly RetrievedChunk[] Chunks =
    [
        new("vat/when", "VAT > When", "You must register if turnover goes over £90,000.", Distance: 0.2),
        new("vat/when", "VAT > Late", "You may have to pay a penalty.", Distance: 0.3),
        new("tax/rates", "Rates", "The standard Personal Allowance is £12,570.", Distance: 0.4),
    ];

    private static readonly ModelCitation Good = new("vat/when", "You must register if turnover goes over £90,000.");

    private static readonly ModelAnswer Covered = new(true, "Over £90,000.", Confidence.High, [Good]);

    private static readonly ModelAnswer NotCovered = new(false, "", Confidence.None, []);

    private static IReadOnlyList<string> Validate(ModelAnswer answer) => AnswerValidator.Validate(answer, Chunks);

    [Fact]
    public void An_answer_quoting_what_was_retrieved_has_no_fault() => Validate(Covered).ShouldBeEmpty();

    [Fact]
    public void Any_chunk_of_the_cited_document_may_hold_the_quote() =>
        Validate(Covered with { Citations = [new("vat/when", "You may have to pay a penalty.")] }).ShouldBeEmpty();

    [Fact]
    public void A_refusal_has_no_fault() => Validate(NotCovered).ShouldBeEmpty();

    [Fact]
    public void A_covered_answer_needs_text() =>
        Validate(Covered with { Answer = "  " }).ShouldHaveSingleItem().ShouldContain("`answer`");

    [Fact]
    public void A_covered_answer_needs_a_citation() =>
        Validate(Covered with { Citations = [] }).ShouldHaveSingleItem().ShouldContain("`citations`");

    [Fact]
    public void A_covered_answer_needs_a_confidence() =>
        Validate(Covered with { Confidence = Confidence.None }).ShouldHaveSingleItem().ShouldContain("`confidence`");

    [Fact]
    public void A_document_that_was_not_retrieved_cannot_be_cited() =>
        Validate(Covered with { Citations = [Good with { DocumentId = "vat/other" }] })
            .ShouldHaveSingleItem()
            .ShouldContain("'vat/other'");

    [Fact]
    public void A_quote_from_another_document_is_a_fault() =>
        Validate(Covered with { Citations = [Good with { DocumentId = "tax/rates" }] })
            .ShouldHaveSingleItem()
            .ShouldContain("'tax/rates'");

    [Fact]
    public void A_quote_joined_across_two_chunks_is_a_fault() =>
        Validate(Covered with { Citations = [new("vat/when", "goes over £90,000. You may have to pay a penalty.")] })
            .Count.ShouldBe(1);

    [Fact]
    public void Two_faults_give_two_messages()
    {
        string changed = $"The standard Personal Allowance is £12,750, {new string('x', 60)}";

        IReadOnlyList<string> faults =
            Validate(Covered with { Citations = [Good with { DocumentId = "vat/other" }, new("tax/rates", changed)] });

        faults.Count.ShouldBe(2);
        faults[0].ShouldContain("'vat/other'");
        faults[1].ShouldContain(changed[..60]);
        faults[1].ShouldNotContain(changed[..61]);
    }

    [Theory]
    [InlineData(9, 9)]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    public void Ten_faults_are_told_at_most(int bad, int told) =>
        Validate(Covered with { Citations = [.. Enumerable.Repeat(Good with { DocumentId = "vat/other" }, bad)] })
            .Count.ShouldBe(told);

    [Fact]
    public void An_id_that_was_made_up_is_told_up_to_the_length_of_the_longest_real_one()
    {
        RetrievedChunk[] chunks = [new(new string('r', 100), "Title", "Text.", Distance: 0.2), .. Chunks];
        string id = new('x', 101);

        string whole = AnswerValidator
            .Validate(Covered with { Citations = [Good with { DocumentId = id[..100] }] }, chunks)
            .ShouldHaveSingleItem();
        string cut = AnswerValidator
            .Validate(Covered with { Citations = [Good with { DocumentId = id }] }, chunks)
            .ShouldHaveSingleItem();

        whole.ShouldContain($"'{id[..100]}'");
        cut.ShouldBe(whole);
    }

    [Fact]
    public void The_most_faults_are_ten_over_the_longest_id()
    {
        IReadOnlyList<string> most = AnswerValidator.MostFaultsOver(Chunks);

        most.Count.ShouldBe(10);
        most.ShouldAllBe(fault => fault.Contains($"'tax/rates': \"{new string('?', 60)}\""));
    }

    [Fact]
    public void A_citation_that_is_null_is_a_fault()
    {
        const string json =
            """{"covered":true,"answer":"A.","confidence":"medium","citations":[null]}""";

        Validate(JsonSerializer.Deserialize<ModelAnswer>(json, AnswerJson.Options).ShouldNotBeNull())
            .ShouldHaveSingleItem()
            .ShouldContain("null");
    }

    [Fact]
    public void A_refusal_cannot_cite() =>
        Validate(NotCovered with { Citations = [Good] }).ShouldHaveSingleItem().ShouldContain("`citations`");

    [Fact]
    public void A_refusal_has_no_confidence() =>
        Validate(NotCovered with { Confidence = Confidence.Low }).ShouldHaveSingleItem().ShouldContain("`confidence`");

    [Fact]
    public void The_reply_is_read_and_written_in_camel_case()
    {
        const string json =
            """{"covered":true,"answer":"A.","confidence":"medium","citations":[{"documentId":"d","quote":"q"}]}""";

        ModelAnswer answer = JsonSerializer.Deserialize<ModelAnswer>(json, AnswerJson.Options).ShouldNotBeNull();

        answer.Confidence.ShouldBe(Confidence.Medium);
        answer.Citations.ShouldBe([new ModelCitation("d", "q")]);
        JsonSerializer.Serialize(answer, AnswerJson.Options).ShouldBe(json);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"covered":true,"answer":"A.","confidence":"medium"}""")]
    [InlineData("""{"covered":true,"answer":null,"confidence":"medium","citations":[]}""")]
    [InlineData("""{"covered":true,"answer":"A.","confidence":"certain","citations":[]}""")]
    [InlineData("""{"covered":true,"answer":"A.","confidence":2,"citations":[]}""")]
    public void A_reply_outside_the_schema_is_not_read(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<ModelAnswer>(json, AnswerJson.Options));
}
