using System.Buffers;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Graphics;

/// <summary>
///     Builds one content stream: the page description operators of ISO 32000-1 §8 and §9, written as
///     bytes into a pooled buffer. Coordinates are PDF user space, in points, origin at the bottom left.
/// </summary>
/// <remarks>
///     Text is shown by glyph id, two bytes each, as a CIDFontType2 with the identity encoding takes it
///     (<see cref="EmbeddedFont" />). <see cref="ShowGlyphs(ReadOnlySpan{ushort}, ReadOnlySpan{int})" />
///     takes kerning as per-glyph adjustments in thousandths of the text space unit, the way <c>TJ</c> wants them.
/// </remarks>
internal sealed class ContentStreamBuilder : IDisposable
{
    private byte[] _buffer;
    private int _length;

    public ContentStreamBuilder(int initialCapacity = 16 * 1024)
    {
        _buffer = ArrayPool<byte>.Shared.Rent(initialCapacity);
    }

    public int Length => _length;

    public ReadOnlySpan<byte> Written => _buffer.AsSpan(0, _length);

    public void Reset() => _length = 0;

    // Graphics state

    public void SaveState() => Op("q"u8);

    public void RestoreState() => Op("Q"u8);

    public void SetLineWidth(double width)
    {
        Number(width);
        Op("w"u8);
    }

    public void SetFillColor(double r, double g, double b)
    {
        Number(r);
        Number(g);
        Number(b);
        Op("rg"u8);
    }

    public void SetStrokeColor(double r, double g, double b)
    {
        Number(r);
        Number(g);
        Number(b);
        Op("RG"u8);
    }

    public void SetFillGray(double gray)
    {
        Number(gray);
        Op("g"u8);
    }

    /// <summary>A dash pattern of <paramref name="on" /> drawn and <paramref name="off" /> skipped, in user units, from the start of the path.</summary>
    public void SetDash(double on, double off)
    {
        Write((byte)'[');
        Number(on);
        Number(off);
        Write((byte)']');
        Write((byte)' ');
        Number(0);
        Op("d"u8);
    }

    public void ClearDash() => Op("[] 0 d"u8);

    /// <summary>Concatenates a matrix to the current transformation: <c>a b c d e f cm</c>.</summary>
    public void Transform(double a, double b, double c, double d, double e, double f)
    {
        Number(a);
        Number(b);
        Number(c);
        Number(d);
        Number(e);
        Number(f);
        Op("cm"u8);
    }

    /// <summary>Paints a form XObject by its resource name.</summary>
    public void DrawForm(string resourceName)
    {
        Ascii("/" + resourceName + " ");
        Op("Do"u8);
    }

    /// <summary><c>/Name gs</c>: an ExtGState from the resources (opacity, blend mode).</summary>
    public void SetGraphicsState(string resourceName)
    {
        Ascii("/" + resourceName + " ");
        Op("gs"u8);
    }

    /// <summary>Opens a marked-content sequence with a tag, as form field appearances wrap their text in <c>/Tx BMC</c>.</summary>
    public void BeginMarkedContent(string tag)
    {
        Ascii("/" + tag + " ");
        Op("BMC"u8);
    }

    /// <summary>Opens a marked-content sequence a structure element owns (§14.7.4.2): <c>/Tag &lt;&lt;/MCID n&gt;&gt; BDC</c>.</summary>
    public void BeginMarkedContent(string tag, int mcid)
    {
        // Written piece by piece: a tagged table opens one of these per cell, and a string per call added up.
        Write((byte)'/');
        Ascii(tag);
        Write(" <</MCID "u8);
        Number(mcid);
        Write(">> "u8);
        Op("BDC"u8);
    }

    /// <summary>
    ///     Opens an artifact (§14.8.2.2): what is drawn but is not content, as a frame or a rule, or a page's running header
    ///     and footer with their <paramref name="subtype" /> under the type Pagination.
    /// </summary>
    public void BeginArtifact(string? subtype = null)
    {
        if (subtype is null)
        {
            Op("/Artifact BMC"u8);
            return;
        }

        Write("/Artifact <</Type /Pagination /Subtype /"u8);
        Ascii(subtype);
        Write(">> "u8);
        Op("BDC"u8);
    }

    public void EndMarkedContent() => Op("EMC"u8);

    // Paths

    public void MoveTo(double x, double y)
    {
        Number(x);
        Number(y);
        Op("m"u8);
    }

    public void LineTo(double x, double y)
    {
        Number(x);
        Number(y);
        Op("l"u8);
    }

    public void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        Number(x1);
        Number(y1);
        Number(x2);
        Number(y2);
        Number(x3);
        Number(y3);
        Op("c"u8);
    }

    public void Rectangle(double x, double y, double width, double height)
    {
        Number(x);
        Number(y);
        Number(width);
        Number(height);
        Op("re"u8);
    }

    public void Stroke() => Op("S"u8);

    public void Fill() => Op("f"u8);

    public void FillAndStroke() => Op("B"u8);

    public void Clip() => Op("W n"u8);

    // Images

    /// <summary>Paints an image XObject into the rectangle, bottom-left at (x, y), in points.</summary>
    public void DrawImage(string resourceName, double x, double y, double width, double height)
    {
        Op("q"u8);
        Number(width);
        Write("0 0 "u8);
        Number(height);
        Number(x);
        Number(y);
        Op("cm"u8);
        Write((byte)'/');
        Ascii(resourceName);
        Op(" Do"u8);
        Op("Q"u8);
    }

    // Text

    public void BeginText() => Op("BT"u8);

    public void EndText() => Op("ET"u8);

    public void SetFont(string resourceName, double size)
    {
        Write((byte)'/');
        Ascii(resourceName);
        Write((byte)' ');
        Number(size);
        Op("Tf"u8);
    }

    /// <summary>Sets the text matrix to a translation: where the next glyphs start.</summary>
    public void SetTextPosition(double x, double y)
    {
        Write("1 0 0 1 "u8);
        Number(x);
        Number(y);
        Op("Tm"u8);
    }

    public void SetTextRise(double rise)
    {
        Number(rise);
        Op("Ts"u8);
    }

    /// <summary>Shows glyphs with no kerning: one string and <c>Tj</c>.</summary>
    public void ShowGlyphs(ReadOnlySpan<ushort> glyphs)
    {
        LiteralGlyphs(glyphs);
        Op("Tj"u8);
    }

    /// <summary>
    ///     Glyph ids as a literal string, two bytes each (the font's encoding is Identity-H), with the
    ///     bytes a literal cannot hold raw escaped: half the bytes of a hexadecimal string, and a
    ///     stream that compresses better.
    /// </summary>
    private void LiteralGlyphs(ReadOnlySpan<ushort> glyphs)
    {
        Ensure(glyphs.Length * 4 + 2);
        _buffer[_length++] = (byte)'(';
        foreach (var glyph in glyphs)
        {
            Escaped((byte)(glyph >> 8));
            Escaped((byte)glyph);
        }

        _buffer[_length++] = (byte)')';
    }

    private void Escaped(byte value)
    {
        switch (value)
        {
            case (byte)'(' or (byte)')' or (byte)'\\':
                _buffer[_length++] = (byte)'\\';
                _buffer[_length++] = value;
                break;
            case (byte)'\r':
                _buffer[_length++] = (byte)'\\';
                _buffer[_length++] = (byte)'r';
                break;
            default:
                _buffer[_length++] = value;
                break;
        }
    }

    /// <summary>
    ///     Shows glyphs with kerning: <paramref name="adjustments" />[i] is added after glyph i, in
    ///     thousandths of the font size, positive moving the next glyph left (as <c>TJ</c> defines it).
    /// </summary>
    public void ShowGlyphs(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> adjustments)
    {
        BeginShowGlyphs();
        AppendGlyphs(glyphs, adjustments);
        EndShowGlyphs();
    }

    private void Number(double value)
    {
        Ensure(33);
        _length += PdfNumber.FormatNumber(_buffer.AsSpan(_length), value);
        _buffer[_length++] = (byte)' ';
    }

    private void Number(int value)
    {
        Ensure(12);
        System.Buffers.Text.Utf8Formatter.TryFormat(value, _buffer.AsSpan(_length), out var written);
        _length += written + 1;
        _buffer[_length - 1] = (byte)' ';
    }

    // A text-showing array built piece by piece: [ <glyphs> adjust <glyphs> … ] TJ

    /// <summary>Opens a <c>TJ</c> array; glyph runs and gaps follow, then <see cref="EndShowGlyphs" />.</summary>
    public void BeginShowGlyphs()
    {
        Write((byte)'[');
    }

    /// <summary>Appends glyphs with their kerning adjustments to the open array.</summary>
    public void AppendGlyphs(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> adjustments)
    {
        var runStart = 0;
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (adjustments[i] == 0)
                continue;
            LiteralGlyphs(glyphs[runStart..(i + 1)]);
            Number(adjustments[i]);
            runStart = i + 1;
        }

        if (runStart < glyphs.Length)
            LiteralGlyphs(glyphs[runStart..]);
    }

    /// <summary>Appends a gap to the open array, in thousandths of the font size, positive moving the next glyph left.</summary>
    public void AppendGap(int thousandths)
    {
        if (thousandths != 0)
            Number(thousandths);
    }

    public void EndShowGlyphs()
    {
        Write((byte)']');
        Op("TJ"u8);
    }

    private void Op(ReadOnlySpan<byte> op)
    {
        Write(op);
        Write((byte)'\n');
    }

    private void Ascii(string text)
    {
        Ensure(text.Length);
        foreach (var c in text)
            _buffer[_length++] = (byte)c;
    }

    private void Write(byte value)
    {
        Ensure(1);
        _buffer[_length++] = value;
    }

    private void Write(ReadOnlySpan<byte> bytes)
    {
        Ensure(bytes.Length);
        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;
    }

    private void Ensure(int count)
    {
        if (_length + count <= _buffer.Length)
            return;
        var grown = ArrayPool<byte>.Shared.Rent(Math.Max(_buffer.Length * 2, _length + count));
        _buffer.AsSpan(0, _length).CopyTo(grown);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = grown;
    }

    public void Dispose()
    {
        if (_buffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = [];
        }
    }
}
