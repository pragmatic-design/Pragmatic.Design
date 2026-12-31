namespace Pragmatic.Pdf;

/// <summary>
///     Words on one baseline, in order along it, their text joined by single spaces, and the box around them. A line ends
///     where the baseline moves or where a gap wider than the font size opens (a column gutter, a table's cells). Its words
///     are <see cref="WordCount" /> consecutive entries of <see cref="PdfPageText.Words" /> from <see cref="FirstWord" />.
/// </summary>
public readonly record struct PdfTextLine(string Text, PdfRectangle Box, int FirstWord, int WordCount);
