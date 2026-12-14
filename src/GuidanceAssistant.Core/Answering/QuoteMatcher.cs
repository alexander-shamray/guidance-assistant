using System.Text;

namespace GuidanceAssistant.Core.Answering;

public static class QuoteMatcher
{
    private const int ShortestQuote = 10;

    /// <summary>
    /// Whether a source holds a quote letter for letter. Only what a reader cannot see is forgiven: the kind and
    /// number of spaces, the bars of a table, and whether quotation marks are curly.
    /// </summary>
    public static bool Contains(string source, string quote)
    {
        string wanted = Normalise(quote);
        return wanted.Length >= ShortestQuote && Normalise(source).Contains(wanted, StringComparison.Ordinal);
    }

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
