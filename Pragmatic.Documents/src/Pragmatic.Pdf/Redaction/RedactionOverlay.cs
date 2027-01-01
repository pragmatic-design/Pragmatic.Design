using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Extraction.Tables;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     What a page draws over its areas once their content is gone: each area's fill, then its text, in Helvetica, as large
///     as fits up to 12 points, centred and upright as the page is shown. All of it is one marked-content sequence tagged
///     <see cref="RedactionContext.OverlayTag" />, which the read-back check passes over.
/// </summary>
internal static class RedactionOverlay
{
    /// <summary>The name the overlay's font takes in the page's resources.</summary>
    public const string FontName = "PragmaticRedactionFont";

    private const double MaxSize = 12;
    private const double Margin = 0.9; // the share of the area's width and height the text may take

    /// <summary>The overlay's operators for <paramref name="areas" />; empty when none has a fill or text.</summary>
    public static byte[] Content(IReadOnlyList<PdfRedactionArea> areas, int rotation)
    {
        using var output = new PooledByteWriter(256);
        foreach (var area in areas)
        {
            if (area.Fill is not { } fill)
                continue;
            var r = area.Bounds;
            Colour(output, fill);
            ContentBytes.Number(output, r.Left);
            ContentBytes.Number(output, r.Bottom);
            ContentBytes.Number(output, r.Width);
            ContentBytes.Number(output, r.Height);
            ContentBytes.Raw(output, "re f\n"u8);
        }

        foreach (var area in areas)
        {
            if (area.OverlayText is { Length: > 0 } text)
                Text(output, area, text, rotation);
        }

        if (output.WrittenCount == 0)
            return [];
        using var wrapped = new PooledByteWriter(output.WrittenCount + 64);
        ContentBytes.Raw(wrapped, "/"u8);
        ContentBytes.Ascii(wrapped, RedactionContext.OverlayTag);
        ContentBytes.Raw(wrapped, " BMC\nq\n"u8);
        ContentBytes.Raw(wrapped, output.WrittenSpan);
        ContentBytes.Raw(wrapped, "Q\nEMC\n"u8);
        return wrapped.WrittenSpan.ToArray();
    }

    /// <summary>Whether any area draws text, and so the page needs the overlay's font.</summary>
    public static bool NeedsFont(IReadOnlyList<PdfRedactionArea> areas)
    {
        foreach (var area in areas)
        {
            if (area.OverlayText is { Length: > 0 })
                return true;
        }

        return false;
    }

    /// <summary>Helvetica, one of the standard fonts every reader has, in WinAnsi.</summary>
    public static PdfDictionary Font() => new PdfDictionary()
        .Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica").Set("Encoding", "WinAnsiEncoding");

    private static void Text(PooledByteWriter output, PdfRedactionArea area, string text, int rotation)
    {
        var codes = Encode(text);
        var metrics = StandardFonts.Find("Helvetica")!;
        var width = 0.0;
        foreach (var code in codes)
            width += (GlyphNames.WinAnsi[code] is { } name ? metrics.WidthOf(name) ?? 500 : 500) / 1000.0;
        var r = area.Bounds;
        var turned = rotation is 90 or 270;
        var (across, up) = turned ? (r.Height, r.Width) : (r.Width, r.Height);
        var size = Math.Min(MaxSize, Math.Min(up * Margin, width > 0 ? across * Margin / width : MaxSize));
        if (!(size > 0))
            return;

        // Turned by the page's rotation about the area's centre, so the text reads upright as the page is shown.
        var radians = rotation * Math.PI / 180;
        var (cos, sin) = (Math.Round(Math.Cos(radians)), Math.Round(Math.Sin(radians)));
        ContentBytes.Raw(output, "q\n"u8);
        foreach (var value in new[] { cos, sin, -sin, cos, (r.Left + r.Right) / 2, (r.Bottom + r.Top) / 2 })
            ContentBytes.Number(output, value);
        ContentBytes.Raw(output, "cm\nBT\n/"u8);
        ContentBytes.Ascii(output, FontName);
        ContentBytes.Raw(output, " "u8);
        ContentBytes.Number(output, size);
        ContentBytes.Raw(output, "Tf\n"u8);
        Colour(output, area.OverlayTextColor);
        ContentBytes.Number(output, -width * size / 2);
        ContentBytes.Number(output, -size * 0.35); // the middle of the capitals on the centre line
        ContentBytes.Raw(output, "Td\n"u8);
        ContentBytes.Hex(output, codes);
        ContentBytes.Raw(output, " Tj\nET\nQ\n"u8);
    }

    private static void Colour(PooledByteWriter output, PdfColor colour)
    {
        ContentBytes.Number(output, colour.R);
        ContentBytes.Number(output, colour.G);
        ContentBytes.Number(output, colour.B);
        ContentBytes.Raw(output, "rg\n"u8);
    }

    /// <summary>The text in WinAnsi, where it agrees with Latin-1; anything else is a question mark.</summary>
    private static byte[] Encode(string text)
    {
        var codes = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
            codes[i] = text[i] is (>= ' ' and <= '~') or (>= ' ' and <= 'ÿ') ? (byte)text[i] : (byte)'?';
        return codes;
    }
}
