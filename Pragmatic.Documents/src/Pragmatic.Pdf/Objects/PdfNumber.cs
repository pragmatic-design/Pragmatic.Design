using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>An integer or a real. Reals are written with at most three decimals and no trailing zeros, as PDF producers do.</summary>
internal sealed class PdfNumber : PdfObject
{
    private static readonly PdfNumber?[] Small = CreateSmall();

    private PdfNumber(double value) => Value = value;

    public double Value { get; }

    public bool IsInteger => Value == Math.Floor(Value) && Math.Abs(Value) < 1e15;

    // Filled as values turn up: a number is immutable, so two threads racing on a slot only make one spare instance.
    public static PdfNumber Of(int value) => (uint)value < (uint)Small.Length ? Small[value] ??= new PdfNumber(value) : new PdfNumber(value);

    public static PdfNumber Of(double value) => new(value);

    public override void WriteTo(IBufferWriter<byte> output) => WriteNumber(output, Value);

    /// <summary>Writes a number the way content streams and dictionaries want it: an integer as such, a real with up to three decimals.</summary>
    public static void WriteNumber(IBufferWriter<byte> output, double value)
    {
        var span = output.GetSpan(32);
        output.Advance(FormatNumber(span, value));
    }

    /// <summary>
    ///     Formats a number into <paramref name="destination" /> (at least 32 bytes) and returns the length:
    ///     an integer as such, otherwise fixed point with up to three decimals and no trailing zeros. Fixed
    ///     point by integer arithmetic, with no floating-point formatting on the way: coordinates and
    ///     adjustments are the bulk of a content stream.
    /// </summary>
    public static int FormatNumber(Span<byte> destination, double value)
    {
        if (!double.IsFinite(value))
            value = 0;
        if (Math.Abs(value) >= 1e15)
            return FormatLarge(destination, value);

        // Three decimals: a thousandth of a point (0.35 µm), well under what any device resolves.
        var scaled = (long)Math.Round(value * 1000, MidpointRounding.AwayFromZero);
        var negative = scaled < 0;
        if (negative)
            scaled = -scaled;
        var integer = scaled / 1000;
        var fraction = (int)(scaled % 1000);

        var i = 0;
        if (negative && scaled != 0)
            destination[i++] = (byte)'-';
        Utf8Formatter.TryFormat(integer, destination[i..], out var written);
        i += written;
        if (fraction == 0)
            return i;

        destination[i++] = (byte)'.';
        var digits = 3;
        while (fraction % 10 == 0)
        {
            fraction /= 10;
            digits--;
        }

        for (var d = digits - 1; d >= 0; d--)
        {
            destination[i + d] = (byte)('0' + fraction % 10);
            fraction /= 10;
        }

        return i + digits;
    }

    private static int FormatLarge(Span<byte> destination, double value)
    {
        if (!value.TryFormat(destination, out var written, "0.###", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("A number did not fit the buffer.");
        return written;
    }

    // Up to 2047: glyph widths, in thousandths of an em, are most of the integers a font carries, and nearly all are below 2000.
    private static PdfNumber?[] CreateSmall() => new PdfNumber?[2048];
}
