using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed class PassageSentenceTests
{
    private static List<PassageSentence> Of(string text, string id = "doc#1") =>
        [.. PassageSentence.Of(new GuidanceChunk(id, "doc", "Title", text))];

    [Fact]
    public void Each_sentence_of_a_passage_stands_alone_and_names_it()
    {
        List<PassageSentence> sentences = Of("You must stop charging VAT. Keep all records for 6 years.\n\nThe end.");

        sentences.Select(sentence => sentence.Text)
            .ShouldBe(["You must stop charging VAT.", "Keep all records for 6 years.", "The end."]);
        sentences.ShouldAllBe(sentence => sentence.PassageId == "doc#1");
    }

    [Fact]
    public void A_list_stays_whole_under_the_sentence_that_introduces_it() =>
        Of("Some rules apply. You cannot claim for:\n\n- cars. Or vans\n- land").Select(sentence => sentence.Text)
            .ShouldBe(
            [
                "Some rules apply.",
                "You cannot claim for:",
                "You cannot claim for:\n\n- cars. Or vans\n- land",
            ]);

    [Fact]
    public void A_list_with_empty_lines_in_it_is_one_list() =>
        Of("If you have spoken to them and:\n\n- they did not help\n\n- you still cannot:\n\n  - submit\n\nTell HMRC.")
            .Select(sentence => sentence.Text)
            .ShouldBe(
            [
                "If you have spoken to them and:",
                "If you have spoken to them and:\n\n- they did not help\n\n- you still cannot:\n\n  - submit",
                "Tell HMRC.",
            ]);

    [Fact]
    public void A_table_after_a_list_does_not_take_the_sentence_that_introduces_the_list() =>
        Of("You cannot claim for:\n\n- cars\n\n| Band | Rate |\n| --- | --- |\n| Basic | 20% |")[^1].Text
            .ShouldBe("| Band | Rate |\n| --- | --- |\n| Basic | 20% |");

    [Fact]
    public void A_table_stays_whole() =>
        Of("| Band | Rate |\n| --- | --- |\n| Basic. Or so | 20% |").Count.ShouldBe(1);

    [Fact]
    public void An_id_changes_with_the_sentence_and_with_its_passage()
    {
        string id = Of("One.").Single().Id;

        Of("One.").Single().Id.ShouldBe(id);
        Of("Two.").Single().Id.ShouldNotBe(id);
        Of("One.", "doc#2").Single().Id.ShouldNotBe(id);
    }

    [Fact]
    public void A_sentence_said_twice_in_a_passage_counts_once() => Of("One. Two. One.").Count.ShouldBe(2);
}
