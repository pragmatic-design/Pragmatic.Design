namespace Pragmatic.Pdf;

/// <summary>
///     The text of one page with its positions: every character the page shows, in content order; the words and lines they
///     form, in the reading order asked for; and the text of those lines.
/// </summary>
public sealed class PdfPageText
{
    internal PdfPageText(int page, IReadOnlyList<PdfTextCharacter> characters, IReadOnlyList<PdfTextWord> words, IReadOnlyList<PdfTextLine> lines, string text)
    {
        Page = page;
        Characters = characters;
        Words = words;
        Lines = lines;
        Text = text;
    }

    /// <summary>The page, from 1.</summary>
    public int Page { get; }

    /// <summary>The characters, in the order the content shows them; spaces the content shows are included.</summary>
    public IReadOnlyList<PdfTextCharacter> Characters { get; }

    /// <summary>The words, line by line in <see cref="Lines" /> order, each line's words in order along it.</summary>
    public IReadOnlyList<PdfTextWord> Words { get; }

    /// <summary>The lines, in the reading order asked for.</summary>
    public IReadOnlyList<PdfTextLine> Lines { get; }

    /// <summary>
    ///     The text: in content order what <see cref="PdfDocument.ExtractText(int)" /> gives; column by column the lines in
    ///     that order, one to a line.
    /// </summary>
    public string Text { get; }
}
