using System.Buffers;
using System.Text;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The positioned text of one page, built as the content shows it: each piece becomes a character with its box, the
///     text in content order is assembled as <see cref="PdfDocument.ExtractText(int)" /> assembles it, and at the end the
///     characters are grouped into words and lines and the lines put in the reading order asked for.
/// </summary>
internal sealed class PageTextBuilder : ITextSink
{
    // A word ends at a gap wider than this share of the font size, a line at a gap wider than the font size.
    private const double WordGap = 0.2;
    private const double LineGap = 1.0;

    // Gathered in pooled arrays and copied once, at their count, into the result: a growing list would leave every step
    // of its growth behind, and at a page's thousand characters those steps are large objects.
    private PdfTextCharacter[] _characters = ArrayPool<PdfTextCharacter>.Shared.Rent(256);
    private (double X, double Y, double Ux, double Uy)[] _ends = ArrayPool<(double, double, double, double)>.Shared.Rent(256);
    private int _count;
    private readonly StringBuilder _contentText = new();
    private readonly TextAssembler _assembler;

    public PageTextBuilder() => _assembler = new TextAssembler(_contentText);

    public void Add(in PositionedText piece)
    {
        _assembler.Add(piece);
        if (piece.Text.Length == 0)
            return;
        var corners = (ReadOnlySpan<(double X, double Y)>)
        [
            (piece.StartX + piece.AscentX, piece.StartY + piece.AscentY), (piece.StartX + piece.DescentX, piece.StartY + piece.DescentY),
            (piece.EndX + piece.AscentX, piece.EndY + piece.AscentY), (piece.EndX + piece.DescentX, piece.EndY + piece.DescentY),
        ];
        double left = double.MaxValue, bottom = double.MaxValue, right = double.MinValue, top = double.MinValue;
        foreach (var (x, y) in corners)
        {
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            bottom = Math.Min(bottom, y);
            top = Math.Max(top, y);
        }

        var dx = piece.EndX - piece.StartX;
        var dy = piece.EndY - piece.StartY;
        var length = Math.Sqrt(dx * dx + dy * dy);
        var (ux, uy) = length > 1e-9 ? (dx / length, dy / length) : (1.0, 0.0);
        if (_count == _characters.Length)
            _characters = Grow(_characters, _count);
        if (_count == _ends.Length)
            _ends = Grow(_ends, _count);

        _ends[_count] = (piece.EndX, piece.EndY, ux, uy);
        _characters[_count++] = new PdfTextCharacter
        {
            Text = piece.Text,
            Box = new PdfRectangle(left, bottom, right, top),
            OriginX = piece.StartX,
            OriginY = piece.StartY,
            Angle = length > 1e-9 ? Math.Atan2(dy, dx) * 180 / Math.PI : 0,
            FontSize = piece.Size,
            FontName = piece.FontName,
            Color = piece.Color,
            RenderingMode = piece.Mode,
            Vertical = piece.Vertical,
        };
    }

    /// <summary>The page's text, its characters grouped and the lines in <paramref name="order" />.</summary>
    public PdfPageText Build(int page, PdfReadingOrder order)
    {
        _assembler.Finish();
        var lines = GroupLines();
        if (order == PdfReadingOrder.Columns)
            lines = XyCut.Order(lines);

        var words = new List<PdfTextWord>();
        var built = new List<PdfTextLine>(lines.Count);
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            var first = words.Count;
            var lineText = new StringBuilder();
            foreach (var (start, count) in line.Words)
            {
                var word = Word(start, count);
                if (lineText.Length > 0)
                    lineText.Append(' ');
                lineText.Append(word.Text);
                words.Add(word);
            }

            built.Add(new PdfTextLine(lineText.ToString(), line.Box, first, words.Count - first));
            if (order == PdfReadingOrder.Columns)
            {
                if (text.Length > 0)
                    text.Append('\n');
                text.Append(lineText);
            }
        }

        var characters = _characters.AsSpan(0, _count).ToArray();
        ArrayPool<PdfTextCharacter>.Shared.Return(_characters, clearArray: true); // its strings are not kept alive by the pool
        ArrayPool<(double, double, double, double)>.Shared.Return(_ends);
        _characters = [];
        _ends = [];
        return new PdfPageText(page, characters, words, built, order == PdfReadingOrder.Columns ? text.ToString() : _contentText.ToString());
    }

    private static T[] Grow<T>(T[] array, int count)
    {
        var larger = ArrayPool<T>.Shared.Rent(array.Length * 2);
        array.AsSpan(0, count).CopyTo(larger);
        ArrayPool<T>.Shared.Return(array, clearArray: true);
        return larger;
    }

    private PdfTextWord Word(int start, int count)
    {
        var text = new StringBuilder();
        var box = _characters[start].Box;
        for (var i = start; i < start + count; i++)
        {
            text.Append(_characters[i].Text);
            box = Union(box, _characters[i].Box);
        }

        return new PdfTextWord(text.ToString(), box, start, count);
    }

    /// <summary>
    ///     The characters in content order cut into lines, where the next one leaves the baseline, goes far back along it, or
    ///     leaves a gap wider than the font size; each line cut into words at spaces and at gaps wider than a fifth of it.
    /// </summary>
    private List<LineGroup> GroupLines()
    {
        var lines = new List<LineGroup>();
        LineGroup? line = null;
        var wordStart = -1;
        for (var i = 0; i < _count; i++)
        {
            var character = _characters[i];
            var blank = string.IsNullOrWhiteSpace(character.Text);
            var (newLine, newWord) = (line is null, false);
            if (i > 0 && line is not null)
            {
                var size = Math.Max(Math.Max(_characters[i - 1].FontSize, character.FontSize), 1e-6);
                var (endX, endY, ux, uy) = _ends[i - 1];
                var gx = character.OriginX - endX;
                var gy = character.OriginY - endY;
                var along = gx * ux + gy * uy;
                var across = Math.Abs(-gx * uy + gy * ux);
                newLine = across > 0.5 * size || along < -1.5 * size || along > LineGap * size;
                newWord = along > WordGap * size;
            }

            if (newLine)
            {
                CloseWord(line, ref wordStart, i);
                line = new LineGroup();
                lines.Add(line);
            }
            else if (newWord || blank)
            {
                CloseWord(line, ref wordStart, i);
            }

            if (blank)
                continue;
            if (wordStart < 0)
                wordStart = i;
            line!.Include(character.Box);
        }

        CloseWord(line, ref wordStart, _count);
        lines.RemoveAll(l => l.Words.Count == 0);
        return lines;
    }

    private static void CloseWord(LineGroup? line, ref int wordStart, int end)
    {
        if (line is not null && wordStart >= 0)
            line.Words.Add((wordStart, end - wordStart));
        wordStart = -1;
    }

    internal static PdfRectangle Union(PdfRectangle a, PdfRectangle b)
        => new(Math.Min(a.Left, b.Left), Math.Min(a.Bottom, b.Bottom), Math.Max(a.Right, b.Right), Math.Max(a.Top, b.Top));
}
