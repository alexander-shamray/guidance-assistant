using System.Text.RegularExpressions;
using GuidanceAssistant.Core.Corpus;
using GuidanceAssistant.Core.Ingestion;

namespace GuidanceAssistant.UnitTests.Ingestion;

public sealed partial class MarkdownChunkerTests
{
    private static readonly ChunkingOptions Small = new(MaxCharacters: 100, OverlapCharacters: 30);

    private static CorpusDocument Document(string markdown) => new(
        new ManifestEntry(
            "self-assessment-tax-returns/deadlines",
            "Self Assessment tax returns: Deadlines",
            new Uri("https://www.gov.uk/self-assessment-tax-returns/deadlines"),
            UpdatedOn: new DateOnly(2026, 4, 6),
            RetrievedOn: new DateOnly(2026, 12, 14),
            Licence: "OGL-UK-3.0",
            ContentHash: GuidanceCorpus.HashOf(markdown)),
        markdown);

    private static IReadOnlyList<GuidanceChunk> Split(string markdown, ChunkingOptions? options = null) =>
        MarkdownChunker.Split(Document(markdown), options ?? new ChunkingOptions());

    [Fact]
    public void A_chunk_never_crosses_a_heading() =>
        Split("## One\n\nFirst.\n\n## Two\n\nSecond.\n")
            .Select(chunk => chunk.Text)
            .ShouldBe(["First.", "Second."]);

    [Fact]
    public void The_heading_path_joins_title_and_headings() =>
        Split("## If you file late\n\nA.\n\n### Penalties\n\nB.\n\n#### Daily\n\nC.\n\n## Paying\n\nD.\n")
            .Select(chunk => chunk.HeadingPath)
            .ShouldBe(
            [
                "Self Assessment tax returns: Deadlines > If you file late",
                "Self Assessment tax returns: Deadlines > If you file late > Penalties",
                "Self Assessment tax returns: Deadlines > If you file late > Penalties > Daily",
                "Self Assessment tax returns: Deadlines > Paying",
            ]);

    [Fact]
    public void A_heading_that_skips_a_level_replaces_the_deeper_one_before_it() =>
        Split("## One\n\n#### Deep\n\nA.\n\n### Middle\n\nB.\n")
            .Select(chunk => chunk.HeadingPath)
            .ShouldBe(
            [
                "Self Assessment tax returns: Deadlines > One > Deep",
                "Self Assessment tax returns: Deadlines > One > Middle",
            ]);

    [Fact]
    public void Text_before_the_first_heading_is_kept_under_the_title()
    {
        GuidanceChunk first = Split("Before.\n\n## One\n\nFirst.\n")[0];

        first.HeadingPath.ShouldBe("Self Assessment tax returns: Deadlines");
        first.Text.ShouldBe("Before.");
        first.DocumentId.ShouldBe("self-assessment-tax-returns/deadlines");
    }

    [Fact]
    public void A_heading_with_nothing_under_it_gives_no_chunk() =>
        Split("## One\n\n### Two\n\nText.\n").Count.ShouldBe(1);

    [Fact]
    public void A_long_section_splits_between_paragraphs_and_overlaps()
    {
        string first = $"{new string('a', 50)}. Short end.";
        string second = $"{new string('b', 60)}.";

        Split($"{first}\n\n{second}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([first, $"Short end.\n\n{second}"]);
    }

    [Fact]
    public void The_words_that_introduce_a_list_are_repeated_above_it()
    {
        string before = $"{new string('a', 50)}.";

        Split($"{before}\n\nYou must send:\n\n- the form we sent you\n- the fee for the year\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe(
            [
                $"{before}\n\nYou must send:",
                "You must send:\n\n- the form we sent you\n- the fee for the year",
            ]);
    }

    [Fact]
    public void An_overlap_that_would_not_fit_is_left_out()
    {
        string first = $"{new string('a', 60)}. Short end.";
        string second = $"{new string('b', 94)}.";

        Split($"{first}\n\n{second}\n", Small).Select(chunk => chunk.Text).ShouldBe([first, second]);
    }

    [Theory]
    [InlineData(49, 1)]
    [InlineData(50, 2)]
    public void Two_paragraphs_share_a_chunk_up_to_the_limit(int second, int chunks) =>
        Split($"{new string('a', 49)}\n\n{new string('b', second)}\n", Small).Count.ShouldBe(chunks);

    [Theory]
    [InlineData(88, true)]
    [InlineData(89, false)]
    public void An_overlap_fits_up_to_the_limit(int length, bool overlaps)
    {
        string second = new('b', length);

        Split($"{new string('a', 50)}. Short end.\n\n{second}\n", Small)[1]
            .Text.ShouldBe(overlaps ? $"Short end.\n\n{second}" : second);
    }

    [Theory]
    [InlineData(21, true)]
    [InlineData(22, false)]
    public void An_overlap_takes_as_many_sentences_as_fit(int length, bool both)
    {
        string last = $"{"Two ".PadRight(length - 1, 'x')}.";
        string second = $"{new string('b', 60)}.";

        Split($"{new string('a', 50)}. One end. {last}\n\n{second}\n", Small)[1]
            .Text.ShouldBe($"{(both ? "One end. " : "")}{last}\n\n{second}");
    }

    [Fact]
    public void A_paragraph_of_several_lines_overlaps_like_any_other()
    {
        string second = $"{new string('b', 60)}.";

        Split($"{new string('a', 50)}.\nA line.\nShort end.\n\n{second}\n", Small)[1]
            .Text.ShouldBe($"A line. Short end.\n\n{second}");
    }

    [Fact]
    public void Empty_lines_beyond_one_are_dropped() =>
        Split("A.\n\n\n\nB.\n").Single().Text.ShouldBe("A.\n\nB.");

    [Fact]
    public void A_long_list_splits_between_items()
    {
        string[] items = [.. Enumerable.Range(1, 6).Select(n => $"- item {n} {new string('x', 30)}")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"{string.Join('\n', items)}\n", Small);

        chunks.Count.ShouldBeGreaterThan(1);
        chunks.SelectMany(chunk => chunk.Text.Split('\n')).ShouldAllBe(line => items.Contains(line));
        items.ShouldAllBe(item => chunks.Any(chunk => chunk.Text.Contains(item)));
    }

    [Fact]
    public void Each_piece_of_a_cut_list_starts_with_the_words_that_introduce_it()
    {
        string[] items = [.. Enumerable.Range(1, 6).Select(n => $"- item {n} {new string('x', 30)}")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"You cannot claim for:\n\n{string.Join('\n', items)}\n", Small);

        chunks.Count.ShouldBeGreaterThan(1);
        chunks.ShouldAllBe(chunk => chunk.Text.StartsWith("You cannot claim for:\n\n- item"));
        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        chunks.SelectMany(chunk => chunk.Text.Split('\n').Skip(2)).ShouldBe(items);
    }

    [Fact]
    public void A_list_that_fits_alone_and_not_with_its_introduction_keeps_the_introduction()
    {
        string[] items = [$"- {new string('a', 44)}", $"- {new string('b', 44)}"];

        Split($"You cannot claim for:\n\n{string.Join('\n', items)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([$"You cannot claim for:\n\n{items[0]}", $"You cannot claim for:\n\n{items[1]}"]);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\n\n")]
    public void An_item_of_a_nested_list_keeps_the_item_it_stands_under(string between)
    {
        string[] lines =
        [
            "- cars, except:",
            $"  - {new string('a', 30)}",
            $"  - {new string('b', 30)}",
            $"- {new string('c', 40)}",
        ];

        Split($"You cannot claim for:\n\n{string.Join(between, lines)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe(
            [
                $"You cannot claim for:\n\n{lines[0]}{between}{lines[1]}",
                $"You cannot claim for:\n\n{lines[0]}\n{lines[2]}",
                $"You cannot claim for:\n\n{lines[3]}",
            ]);
    }

    [Fact]
    public void The_items_an_item_stands_under_are_repeated_from_the_outermost_in()
    {
        const string Above = "- cars, except:\n  - vans, except:\n";
        string[] items = [$"    - {new string('a', 30)}", $"    - {new string('b', 30)}"];

        Split($"{Above}{string.Join('\n', items)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([$"{Above}{items[0]}", $"{Above}{items[1]}"]);
    }

    [Fact]
    public void A_list_of_exactly_the_limit_is_kept_whole()
    {
        string before = $"{new string('a', 35)}.";
        string list = $"- {new string('b', 30)}\n- {new string('c', 30)}\n- {new string('d', 32)}";

        list.Length.ShouldBe(Small.MaxCharacters);
        Split($"{before}\n\n{list}\n", Small).Select(chunk => chunk.Text).ShouldBe([before, list]);
    }

    [Fact]
    public void Only_the_sentence_before_a_list_introduces_it_and_an_abbreviation_does_not_end_one()
    {
        string[] items = [.. Enumerable.Range(1, 4).Select(n => $"- item {n} {new string('x', 30)}")];
        string introduction = "You cannot claim costs, e.g. these:";

        IReadOnlyList<GuidanceChunk> chunks =
            Split($"Read this first. {introduction}\n\n{string.Join('\n', items)}\n", Small);

        chunks.Count.ShouldBeGreaterThan(2);
        chunks.Skip(1).ShouldAllBe(chunk => chunk.Text.StartsWith($"{introduction}\n\n- item"));
    }

    [Fact]
    public void An_item_that_fits_a_chunk_only_without_its_introduction_is_cut_between_words()
    {
        string[] words = [.. Enumerable.Range(10, 13).Select(n => $"word{n}")];

        IReadOnlyList<GuidanceChunk> chunks =
            Split($"You cannot claim for:\n\n- {string.Join(' ', words)}\n", Small);

        chunks.Count.ShouldBe(2);
        chunks.ShouldAllBe(chunk => chunk.Text.StartsWith("You cannot claim for:\n\n"));
        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        chunks.SelectMany(chunk => chunk.Text.Split("\n\n")[1].TrimStart('-', ' ').Split(' ')).ShouldBe(words);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void An_introduction_is_repeated_up_to_half_a_chunk(int length, bool repeated)
    {
        string introduction = $"{"You cannot claim ".PadRight(length - 3, 'y')}:\n\n";
        string[] items = [.. Enumerable.Range(1, 4).Select(n => $"- item {n} {new string('x', 30)}")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"{introduction}{string.Join('\n', items)}\n", Small);

        introduction.Length.ShouldBe(length);
        chunks.Skip(1).ShouldAllBe(chunk => chunk.Text.StartsWith($"{(repeated ? introduction : "")}- item"));
        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
    }

    [Fact]
    public void A_second_paragraph_of_an_item_does_not_end_the_list()
    {
        const string Introduction = "You cannot claim for:";
        string[] blocks = ["- cars", $"  This includes {new string('v', 40)}.", $"- {new string('a', 40)}", "- wages"];

        Split($"{Introduction}\n\n{string.Join("\n\n", blocks)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe(
            [
                $"{Introduction}\n\n{blocks[0]}\n\n{blocks[1]}",
                $"{Introduction}\n\n{blocks[2]}\n\n{blocks[3]}",
            ]);
    }

    [Fact]
    public void A_second_paragraph_stands_under_its_own_item_and_not_under_the_one_nested_before_it()
    {
        const string Introduction = "You cannot claim for:";
        string[] blocks = ["- cars", $"  - {new string('n', 50)}", $"  This includes {new string('v', 40)}."];

        Split($"{Introduction}\n\n{string.Join("\n\n", blocks)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe(
            [
                $"{Introduction}\n\n{blocks[0]}\n\n{blocks[1]}",
                $"{Introduction}\n\n{blocks[0]}\n{blocks[2]}",
            ]);
    }

    [Fact]
    public void A_second_paragraph_of_an_item_is_not_repeated_above_what_follows_the_list()
    {
        string list = $"You cannot claim for:\n\n- cars\n\n  {new string('v', 40)}. Vans too.";
        string after = $"You can claim for {new string('b', 50)}.";

        Split($"{list}\n\n{after}\n", Small).Select(chunk => chunk.Text).ShouldBe([list, after]);
    }

    [Fact]
    public void An_id_is_made_from_what_is_embedded()
    {
        GuidanceChunk chunk = Split("## One\n\nFirst.\n").Single();

        chunk.TextToEmbed.ShouldBe("Self Assessment tax returns: Deadlines > One\n\nFirst.");
        chunk.Id.ShouldBe($"self-assessment-tax-returns/deadlines#{GuidanceCorpus.HashOf(chunk.TextToEmbed)[..12]}");
    }

    [Fact]
    public void Items_of_a_list_are_not_repeated_above_what_follows_it()
    {
        string list = $"You cannot claim for:\n\n- {new string('a', 40)}\n- wages";
        string after = $"You can claim for {new string('b', 50)}.";

        Split($"{list}\n\n{after}\n", Small).Select(chunk => chunk.Text).ShouldBe([list, after]);
    }

    [Fact]
    public void The_version_of_the_chunks_changes_with_how_they_are_cut()
    {
        GuidanceCorpus corpus = GuidanceCorpus.Of([Document($"{new string('a', 60)}.\n\n{new string('b', 60)}.\n")]);

        CorpusChunks chunks = CorpusChunks.Of(corpus);

        chunks.Version.ShouldMatch("^[0-9a-f]{12}$");
        CorpusChunks.Of(corpus).Version.ShouldBe(chunks.Version);
        CorpusChunks.Of(corpus, Small).Version.ShouldNotBe(chunks.Version);
    }

    [Fact]
    public void A_table_is_not_split_inside_a_row_and_repeats_its_header()
    {
        string[] rows = [.. Enumerable.Range(1, 5).Select(n => $"| Band number {n} | {n}0% of it |")];
        string table = $"| Band | Rate |\n| --- | --- |\n{string.Join('\n', rows)}\n";

        IReadOnlyList<GuidanceChunk> chunks = Split(table, Small);

        chunks.Count.ShouldBeGreaterThan(1);
        chunks.ShouldAllBe(chunk => chunk.Text.StartsWith("| Band | Rate |\n| --- | --- |\n| Band number"));
        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        chunks.SelectMany(chunk => chunk.Text.Split('\n').Skip(2)).ShouldBe(rows);
    }

    private const string Header = "| Band | Rate |\n| --- | --- |\n";

    [Fact]
    public void A_cut_table_fills_each_chunk_with_rows()
    {
        string[] rows = [.. Enumerable.Range(1, 7).Select(n => $"| Band {n} | {n}0% |")];

        Split($"Rates.\n\n{Header}{string.Join('\n', rows)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe(
            [
                $"Rates.\n\n{Header}{string.Join('\n', rows[..3])}",
                $"{Header}{string.Join('\n', rows[3..])}",
            ]);
    }

    [Fact]
    public void A_table_of_exactly_the_limit_is_kept_whole()
    {
        string table = $"{Header}| {new string('x', 30)} |\n| {new string('y', 31)} |";

        table.Length.ShouldBe(Small.MaxCharacters);
        Split($"Rates.\n\n{table}\n", Small).Select(chunk => chunk.Text).ShouldBe(["Rates.", table]);
    }

    [Fact]
    public void The_only_row_of_a_table_is_kept_whole_beyond_the_limit()
    {
        string table = $"{Header}| {string.Join(' ', Enumerable.Repeat("word", 30))} |";

        Split($"{table}\n", Small).Single().Text.ShouldBe(table);
    }

    [Fact]
    public void A_line_that_only_starts_like_a_row_is_cut_as_text()
    {
        string[] words = [.. Enumerable.Range(10, 30).Select(n => $"word{n}")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"| {string.Join(' ', words)}\n", Small);

        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        chunks.SelectMany(chunk => chunk.Text.TrimStart('|', ' ').Split(' ')).ShouldBe(words);
    }

    private static readonly ChunkingOptions Medium = new(MaxCharacters: 160, OverlapCharacters: 30);

    private const string InnerHeader = "  | Band | Rate |\n  | --- | --- |\n";

    private static string[] InnerRows(int count) =>
        [.. Enumerable.Range(1, count).Select(n => $"  | Band {n} | {n}0% |")];

    [Theory]
    [InlineData("- on income", "\n\n")]
    [InlineData("- on income", "\n")]
    // With the table's header this one is over half a chunk, and the item still has to stay.
    [InlineData("- on income, whichever of these bands it falls in", "\n\n")]
    public void A_table_inside_an_item_repeats_the_item_and_its_own_header(string item, string between)
    {
        string[] rows = InnerRows(12);

        IReadOnlyList<GuidanceChunk> chunks =
            Split($"The rates are:\n\n{item}{between}{InnerHeader}{string.Join('\n', rows)}\n", Medium);

        GuidanceChunk[] holdingRows = [.. chunks.Where(chunk => rows.Any(row => chunk.Text.Contains(row)))];
        holdingRows.Length.ShouldBeGreaterThan(1);
        holdingRows.ShouldAllBe(chunk => chunk.Text.StartsWith($"The rates are:\n\n{item}\n"));
        holdingRows.ShouldAllBe(
            chunk => chunk.Text.Contains($"{InnerHeader}{rows.First(row => chunk.Text.Contains(row))}"));
        holdingRows.ShouldAllBe(chunk => chunk.Text.Length <= Medium.MaxCharacters);
        rows.ShouldAllBe(row => holdingRows.Count(chunk => chunk.Text.Contains(row)) == 1);
    }

    [Fact]
    public void The_header_of_a_table_inside_an_item_is_never_parted_from_its_first_row()
    {
        string[] rows = InnerRows(7);

        // Whatever the length of the item before it, and so wherever the chunk would end.
        foreach (int length in Enumerable.Range(60, 90))
        {
            string markdown =
                $"- a\n\n- {new string('x', length)}\n\n- b\n\n{InnerHeader}{string.Join('\n', rows)}\n";

            Split(markdown, Medium)
                .Where(chunk => chunk.Text.Contains("| Band | Rate |") || chunk.Text.Contains("| --- |"))
                .ShouldAllBe(chunk => chunk.Text.Contains($"{InnerHeader}  | Band "), $"after {length}");
        }
    }

    [Fact]
    public void An_item_right_under_a_table_does_not_get_its_header()
    {
        string next = $"- {new string('n', 100)}";

        IReadOnlyList<GuidanceChunk> chunks =
            Split($"- b\n\n{InnerHeader}{string.Join('\n', InnerRows(5))}\n{next}\n", Medium);

        chunks.Single(chunk => chunk.Text.Contains(next)).Text.ShouldBe(next);
    }

    [Fact]
    public void An_item_under_a_table_with_no_rows_is_still_an_item()
    {
        string nested = $"  - {new string('v', 60)}";

        Split($"- income\n\n{InnerHeader}- cars, except:\n  - electric cars\n{nested}\n", Small)
            [^1].Text.ShouldBe($"- cars, except:\n{nested}");
    }

    [Fact]
    public void A_table_that_ends_a_list_without_a_row_is_kept()
    {
        string list = $"- on income\n{InnerHeader.TrimEnd()}";

        Split($"{list}\n").Single().Text.ShouldBe(list);
    }

    [Theory]
    [InlineData(122, true)]
    [InlineData(123, false)]
    public void The_header_stays_with_a_first_row_up_to_the_limit(int length, bool fits)
    {
        string wide = $"  | {new string('w', length - 6)} |";
        string next = InnerRows(1)[0];

        Split($"- b\n\n{InnerHeader}{wide}\n{next}\n", Medium)
            .Select(chunk => chunk.Text)
            .ShouldBe(fits
                ? ["- b", $"- b\n{InnerHeader}{wide}", $"- b\n{InnerHeader}{next}"]
                : [$"- b\n\n{InnerHeader.TrimEnd()}", $"- b\n{wide}\n{next}"]);
    }

    [Theory]
    [InlineData(122, true)]
    [InlineData(123, false)]
    public void The_header_is_repeated_above_a_later_row_up_to_the_limit(int length, bool fits)
    {
        string first = InnerRows(1)[0];
        string wide = $"  | {new string('w', length - 6)} |";

        Split($"- b\n\n{InnerHeader}{first}\n{wide}\n", Medium)
            .Select(chunk => chunk.Text)
            .ShouldBe([$"- b\n\n{InnerHeader}{first}", $"- b\n{(fits ? InnerHeader : "")}{wide}"]);
    }

    [Theory]
    // It starts on the item's own line, so no header can be told from its rows.
    [InlineData("- | Band | Rate |\n  | --- | --- |")]
    [InlineData("- on income\n  | no table")]
    [InlineData("- on income\n\n  | no table")]
    public void Rows_with_no_header_above_them_are_not_repeated(string start)
    {
        string[] rows = InnerRows(12);
        string markdown = $"{start}\n{string.Join('\n', rows)}";

        IReadOnlyList<GuidanceChunk> chunks = Split($"{markdown}\n", Medium);

        rows.ShouldAllBe(row => chunks.Count(chunk => chunk.Text.Contains(row)) == 1);
        chunks.SelectMany(chunk => chunk.Text.Split('\n')).Except(markdown.Split('\n')).ShouldBeEmpty();
    }

    [Fact]
    public void A_row_that_fits_a_chunk_only_without_the_header_is_kept_whole()
    {
        string wide = $"  | Band 2 | {string.Join(' ', Enumerable.Repeat("word", 23))} |";

        Split($"- b\n\n{InnerHeader}  | Band 1 | 10% |\n{wide}\n", Medium)
            .Count(chunk => chunk.Text.Contains(wide))
            .ShouldBe(1);
    }

    [Fact]
    public void A_paragraph_longer_than_the_limit_splits_between_sentences()
    {
        string[] sentences = [.. Enumerable.Range(1, 5).Select(n => $"Sentence {n} {new string('x', 30)}.")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"{string.Join(' ', sentences)}\n", Small);

        chunks.Count.ShouldBeGreaterThan(1);
        chunks.ShouldAllBe(chunk => chunk.Text.StartsWith("Sentence") && chunk.Text.EndsWith('.'));
        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        sentences.ShouldAllBe(sentence => chunks.Any(chunk => chunk.Text.Contains(sentence)));
    }

    [Fact]
    public void The_sentences_of_a_cut_paragraph_stay_one_paragraph()
    {
        string[] sentences = [.. "ABC".Select(letter => $"{new string(letter, 44)}.")];

        Split($"Before.\n\n{string.Join(' ', sentences)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([$"Before.\n\n{sentences[0]} {sentences[1]}", sentences[2]]);
    }

    [Fact]
    public void A_paragraph_of_exactly_the_limit_is_kept_whole()
    {
        string before = $"{new string('a', 35)}.";
        string paragraph = $"{new string('B', 49)}. {new string('C', 48)}.";

        paragraph.Length.ShouldBe(Small.MaxCharacters);
        Split($"{before}\n\n{paragraph}\n", Small).Select(chunk => chunk.Text).ShouldBe([before, paragraph]);
    }

    [Fact]
    public void A_sentence_of_exactly_the_limit_is_kept_whole()
    {
        string sentence = $"Long {new string('x', 94)}.";

        sentence.Length.ShouldBe(Small.MaxCharacters);
        Split($"Short one. {sentence}\n", Small).Select(chunk => chunk.Text).ShouldBe(["Short one.", sentence]);
    }

    [Fact]
    public void A_word_longer_than_the_limit_is_cut_at_the_limit() =>
        Split($"{new string('x', 150)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([new string('x', 100), new string('x', 50)]);

    [Theory]
    [InlineData("\u00A0")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void A_sentence_longer_than_the_limit_is_cut_at_whitespace_of_any_kind(string space) =>
        Split($"{new string('a', 60)}{space}{new string('b', 60)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([new string('a', 60), new string('b', 60)]);

    [Fact]
    public void A_cut_inside_a_word_keeps_the_two_halves_of_a_character_together() =>
        Split($"{new string('a', 99)}\U0001F600{new string('b', 20)}\n", Small)
            .Select(chunk => chunk.Text)
            .ShouldBe([new string('a', 99), $"\U0001F600{new string('b', 20)}"]);

    [Fact]
    public void A_sentence_longer_than_the_limit_splits_between_words()
    {
        string[] words = [.. Enumerable.Range(100, 60).Select(n => $"word{n}")];

        IReadOnlyList<GuidanceChunk> chunks = Split($"{string.Join(' ', words)}\n", Small);

        chunks.ShouldAllBe(chunk => chunk.Text.Length <= Small.MaxCharacters);
        chunks.SelectMany(chunk => chunk.Text.Split(' ')).Distinct().ShouldBe(words);
    }

    [Fact]
    public void Adding_a_section_above_keeps_the_ids_below()
    {
        string id = Split("## Two\n\nSecond.\n").Single().Id;

        id.ShouldMatch("^self-assessment-tax-returns/deadlines#[0-9a-f]{12}$");
        Split("## One\n\nFirst.\n\n## Two\n\nSecond.\n")[1].Id.ShouldBe(id);
        Split("## Two\n\nSecond, changed.\n").Single().Id.ShouldNotBe(id);
    }

    [Fact]
    public void Two_identical_sections_get_two_ids()
    {
        IReadOnlyList<GuidanceChunk> chunks = Split("## For example\n\nSame.\n\n## For example\n\nSame.\n");

        chunks[1].Id.ShouldBe($"{chunks[0].Id}-2");
    }

    [Fact]
    public void Every_sentence_of_the_real_corpus_is_in_some_chunk()
    {
        GuidanceCorpus corpus = GuidanceCorpus.Load(RepositoryRoot.Combine("data", "corpus"));

        List<string> lost = [];
        foreach (CorpusDocument document in corpus.Documents)
        {
            IReadOnlyList<GuidanceChunk> chunks = MarkdownChunker.Split(document, new ChunkingOptions());
            lost.AddRange(
                from line in document.Markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                where !Heading().IsMatch(line)
                from sentence in SentenceEnd().Split(line)
                where !chunks.Any(chunk => chunk.Text.Contains(sentence, StringComparison.Ordinal))
                select $"{document.Entry.Id}: {sentence}");

            chunks.ShouldAllBe(chunk => chunk.Text.Length <= 1600);
            chunks.Select(chunk => chunk.Id).ShouldBeUnique();
        }

        lost.ShouldBeEmpty();
    }

    [GeneratedRegex("^#{1,6} ")]
    private static partial Regex Heading();

    [GeneratedRegex(@"(?<=[.!?]) ")]
    private static partial Regex SentenceEnd();
}
