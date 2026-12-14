using System.Text;
using System.Text.RegularExpressions;

namespace GuidanceAssistant.Core.Answering;

public static partial class QuoteMatcher
{
    private const int ShortestQuote = 10;

    // Between two letters or digits these belong to the word: £90,000, 10.50, self-employed, don't.
    private const string Joiners = ",.-‑'";

    /// <summary>
    /// Whether a source holds a quote letter for letter. Only layout is forgiven: the kind and number of spaces, the
    /// bars of a table, the bullets of a list, and whether quotation marks are curly. A quote that starts or ends
    /// inside a word or a number is not found, because "£90" is not what "£90,000" says.
    /// </summary>
    public static bool Contains(string source, string quote) =>
        // As it stands first: a quote on one line may have kept the bullets that the source has on lines of their own.
        Holds(source, quote) || Holds(Bullet().Replace(source, " "), Bullet().Replace(quote, " "));

    private static bool Holds(string source, string quote)
    {
        string wanted = Normalise(quote);
        if (wanted.Length < ShortestQuote)
            return false;

        string text = Normalise(source);
        for (int start = text.IndexOf(wanted, StringComparison.Ordinal);
             start >= 0;
             start = text.IndexOf(wanted, start + 1, StringComparison.Ordinal))
        {
            if (!CutsWord(text, start) && !CutsWord(text, start + wanted.Length))
                return true;
        }

        return false;
    }

    private static bool CutsWord(string text, int at)
    {
        if (at == 0 || at == text.Length)
            return false;

        bool before = char.IsLetterOrDigit(text[at - 1]);
        bool after = char.IsLetterOrDigit(text[at]);
        if (before && after)
            return true;

        if (text[at] == '%')
            return char.IsDigit(text[at - 1]);

        return (before && Joins(text, at)) || (after && Joins(text, at - 1));
    }

    private static bool Joins(string text, int at) =>
        Joiners.Contains(text[at])
        && at > 0 && char.IsLetterOrDigit(text[at - 1])
        && at + 1 < text.Length && char.IsLetterOrDigit(text[at + 1]);

    // Only before a space: a line that begins with "-5%" begins with a number.
    [GeneratedRegex(@"^\s*[-*•]\s", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Bullet();

    private static string Normalise(string text)
    {
        StringBuilder normal = new(text.Length);
        foreach (char c in text)
        {
            char plain = c switch
            {
                '|' => ' ',
                '‘' or '’' or '‚' or '‛' => '\'',
                '“' or '”' or '„' or '‟' => '"',
                _ when char.IsWhiteSpace(c) => ' ',
                _ => c,
            };
            if (plain != ' ' || (normal.Length > 0 && normal[^1] != ' '))
                normal.Append(plain);
        }

        return normal.ToString().TrimEnd();
    }
}
