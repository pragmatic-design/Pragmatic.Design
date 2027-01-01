using System.Buffers;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Redaction;

/// <summary>Writes the pieces of a content stream a redaction makes: operators, numbers, strings, the clip that keeps an area out.</summary>
internal static class ContentBytes
{
    // What a clip keeping areas out is drawn against: far beyond any page, in default user space.
    private const double Far = 1e6;

    public static void Raw(IBufferWriter<byte> output, ReadOnlySpan<byte> bytes) => output.Write(bytes);

    public static void Ascii(IBufferWriter<byte> output, string text)
    {
        var span = output.GetSpan(text.Length);
        for (var i = 0; i < text.Length; i++)
            span[i] = (byte)text[i];
        output.Advance(text.Length);
    }

    public static void Number(IBufferWriter<byte> output, double value)
    {
        PdfNumber.Of(Math.Round(value, 4)).WriteTo(output);
        Raw(output, " "u8);
    }

    public static void Hex(IBufferWriter<byte> output, ReadOnlySpan<byte> bytes)
    {
        var span = output.GetSpan(bytes.Length * 2 + 2);
        span[0] = (byte)'<';
        for (var i = 0; i < bytes.Length; i++)
        {
            span[1 + i * 2] = Digit(bytes[i] >> 4);
            span[2 + i * 2] = Digit(bytes[i] & 0xF);
        }

        span[1 + bytes.Length * 2] = (byte)'>';
        output.Advance(bytes.Length * 2 + 2);
    }

    /// <summary>
    ///     <c>q</c> and a clip that keeps every area out, in the user space <paramref name="ctm" /> maps to default space: one
    ///     even-odd clip for each area, the far rectangle around the area, so the clips together leave out their union. False, and
    ///     nothing written, when the space is flattened and nothing drawn in it shows.
    /// </summary>
    public static bool ExcludeAreas(IBufferWriter<byte> output, IReadOnlyList<PdfRectangle> areas, in PdfMatrix ctm)
    {
        if (!ctm.TryInvert(out var inverse))
            return false;
        Raw(output, "q\n"u8);
        foreach (var area in areas)
        {
            Quad(output, inverse, new PdfRectangle(-Far, -Far, Far, Far));
            Quad(output, inverse, area);
            Raw(output, "W* n\n"u8);
        }

        return true;
    }

    private static void Quad(IBufferWriter<byte> output, in PdfMatrix matrix, in PdfRectangle r)
    {
        Point(output, matrix, r.Left, r.Bottom, "m\n"u8);
        Point(output, matrix, r.Right, r.Bottom, "l\n"u8);
        Point(output, matrix, r.Right, r.Top, "l\n"u8);
        Point(output, matrix, r.Left, r.Top, "l\n"u8);
        Raw(output, "h\n"u8);
    }

    private static void Point(IBufferWriter<byte> output, in PdfMatrix matrix, double x, double y, ReadOnlySpan<byte> op)
    {
        var (px, py) = matrix.Apply(x, y);
        Number(output, px);
        Number(output, py);
        Raw(output, op);
    }

    private static byte Digit(int value) => (byte)(value < 10 ? '0' + value : 'A' + value - 10);
}
