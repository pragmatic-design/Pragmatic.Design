using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A footnote's entry, laid out when its mark is shaped: its lines (rented, returned once drawn), the
///     indent of the first, and the height they take at the foot of the page.
/// </summary>
internal sealed record FootnoteEntry(List<Line> Lines, TextStyle Style, double Indent, double Height);
