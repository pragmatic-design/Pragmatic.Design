using System.Text;

namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     How alike two extractions of a page are, over their words: the text NFKC-normalised (a ligature is its letters) and
///     split at white space, so where each reader puts a space or a line break counts only when it splits or joins a word.
/// </summary>
internal static class TextSimilarity
{
    public static string[] Words(string text) =>
        text.Normalize(NormalizationForm.FormKC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    ///     1 less the word edit distance over the longer word count: the same words in the same order is 1, and reading
    ///     order counts, since a column read after the other is a run of words out of place.
    /// </summary>
    public static double Sequence(string[] a, string[] b)
    {
        if (a.Length == 0 && b.Length == 0)
            return 1;
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (string.Equals(a[i - 1], b[j - 1], StringComparison.Ordinal) ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }

            (previous, current) = (current, previous);
        }

        return 1 - (double)previous[b.Length] / Math.Max(a.Length, b.Length);
    }

    /// <summary>The F1 of the two word multisets: the words both found, whatever their order.</summary>
    public static double Bag(string[] a, string[] b)
    {
        if (a.Length == 0 && b.Length == 0)
            return 1;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var word in a)
            counts[word] = counts.GetValueOrDefault(word) + 1;
        var common = 0;
        foreach (var word in b)
        {
            if (counts.GetValueOrDefault(word) is > 0 and var left)
            {
                counts[word] = left - 1;
                common++;
            }
        }

        return 2.0 * common / (a.Length + b.Length);
    }
}
