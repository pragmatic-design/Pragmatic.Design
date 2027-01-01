using System.Text;
using System.Text.RegularExpressions;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     Finds areas to redact in the text of a page: each line read as extraction reads it (its words' characters, a space
///     between words), every match of the pattern an area, the box around the characters it covers.
/// </summary>
internal static class RedactionSearch
{
    public static void Find(PdfPageText page, Regex pattern, PdfRedactionPattern? preset, PdfRedactionSearch search, List<PdfRedactionArea> into)
    {
        var text = new StringBuilder();
        var owners = new List<int>(); // the character each char of the line's text comes from; -1 for the space between words
        foreach (var line in page.Lines)
        {
            text.Clear();
            owners.Clear();
            for (var w = line.FirstWord; w < line.FirstWord + line.WordCount; w++)
            {
                if (w > line.FirstWord)
                {
                    text.Append(' ');
                    owners.Add(-1);
                }

                var word = page.Words[w];
                for (var c = word.FirstCharacter; c < word.FirstCharacter + word.CharacterCount; c++)
                {
                    text.Append(page.Characters[c].Text);
                    for (var k = 0; k < page.Characters[c].Text.Length; k++)
                        owners.Add(c);
                }
            }

            var lineText = text.ToString();
            foreach (Match match in pattern.Matches(lineText))
            {
                var length = preset is { } kind ? RedactionPresets.Accept(kind, match.Value) : match.Length;
                if (length > 0 && Bounds(page, owners, match.Index, length) is { } bounds)
                    into.Add(new PdfRedactionArea(page.Page, bounds) { Fill = search.Fill, OverlayText = search.OverlayText });
            }
        }
    }

    private static PdfRectangle? Bounds(PdfPageText page, List<int> owners, int start, int length)
    {
        PdfRectangle? bounds = null;
        for (var i = start; i < start + length; i++)
        {
            if (owners[i] < 0)
                continue;
            var box = page.Characters[owners[i]].Box;
            bounds = bounds is { } b
                ? new PdfRectangle(Math.Min(b.Left, box.Left), Math.Min(b.Bottom, box.Bottom), Math.Max(b.Right, box.Right), Math.Max(b.Top, box.Top))
                : box;
        }

        return bounds is { Width: > 0, Height: > 0 } ? bounds : null;
    }
}
