using System.Globalization;

namespace Pragmatic.Pdf;

/// <summary>An RGB colour, each component from 0 to 255: the colour of a stamp's text or of an annotation.</summary>
public readonly record struct PdfColor(byte Red, byte Green, byte Blue)
{
    /// <summary>Black.</summary>
    public static PdfColor Black => new(0, 0, 0);

    /// <summary>The yellow of a note or a highlighter.</summary>
    public static PdfColor Yellow => new(255, 215, 0);

    /// <summary>The colour written as <c>#RRGGBB</c>, the <c>#</c> optional.</summary>
    /// <exception cref="FormatException"><paramref name="hex" /> is not six hexadecimal digits.</exception>
    public static PdfColor Parse(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        var digits = hex.AsSpan().TrimStart('#');
        if (digits.Length != 6 || !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"'{hex}' is not a colour written as #RRGGBB.");
        return new PdfColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    internal double R => Red / 255.0;

    internal double G => Green / 255.0;

    internal double B => Blue / 255.0;
}
