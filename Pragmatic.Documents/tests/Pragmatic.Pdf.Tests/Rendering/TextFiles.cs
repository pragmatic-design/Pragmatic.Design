using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Extraction;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Fonts for the text rendering tests: the standard 14 by name, and programs embedded in each of the forms ISO 32000-1
///     §9.9 allows, made from the test fonts the font parser's tests keep (DejaVu Sans, and the CFF and Type 1 fonts fontTools
///     made from it, see their <c>references.json</c>).
/// </summary>
internal static class TextFiles
{
    private static string Directory => Path.Combine(AppContext.BaseDirectory, "References", "Fonts");

    public static byte[] DejaVuSans => File.ReadAllBytes(Path.Combine(Directory, "DejaVuSans.ttf"));

    /// <summary>The OpenType font with CFF outlines.</summary>
    public static byte[] CffOpenType => File.ReadAllBytes(Path.Combine(Directory, "PragmaticCffTestSans.otf"));

    /// <summary>The OpenType font whose Aacute is a Type 2 seac of A and acute.</summary>
    public static byte[] SeacOpenType => File.ReadAllBytes(Path.Combine(Directory, "PragmaticCffSeacTestSans.otf"));

    /// <summary>The <c>CFF </c> table of <see cref="CffOpenType" />, as a PDF embeds it in <c>FontFile3</c> of subtype Type1C.</summary>
    public static byte[] BareCff => CffTable(CffOpenType);

    /// <summary>The <c>CFF </c> table of an OpenType font.</summary>
    public static byte[] CffTable(byte[] openType)
    {
        var font = TrueTypeFont.Parse(openType);
        Assert.True(font.TryGetTableRange("CFF ", out var offset, out var length));
        return font.Data.Slice(offset, length).ToArray();
    }

    /// <summary>The Type 1 program, as a PDF embeds it in <c>FontFile</c>.</summary>
    public static byte[] Type1Program => File.ReadAllBytes(Path.Combine(Directory, "PragmaticType1TestSans.t1"));

    /// <summary>Liberation Sans, the face the renderer draws Helvetica in, as the package carries it.</summary>
    public static byte[] LiberationSans
    {
        get
        {
            using var stream = typeof(PdfDocument).Assembly.GetManifestResourceStream("Pragmatic.Pdf.Rendering.Fonts.LiberationSans-Regular.ttf");
            Assert.NotNull(stream);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    /// <summary>Every pixel of the two images within <paramref name="tolerance" /> on each channel.</summary>
    public static void AssertSameImage(PixelBuffer expected, PixelBuffer actual, int tolerance = 2)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        for (var y = 0; y < expected.Height; y++)
        {
            var e = expected.Row(y);
            var a = actual.Row(y);
            for (var i = 0; i < e.Length; i++)
                if (Math.Abs(e[i] - a[i]) > tolerance)
                    Assert.Fail($"Pixel ({i / 4}, {y}) channel {i % 4} is {a[i]}, expected {e[i]} within {tolerance}.");
        }
    }

    /// <summary>How many pixels differ by more than 32 on some channel: a change a test can see, not smoothing.</summary>
    public static int Differing(PixelBuffer one, PixelBuffer other)
    {
        var count = 0;
        for (var y = 0; y < one.Height; y++)
        {
            var a = one.Row(y);
            var b = other.Row(y);
            for (var x = 0; x < one.Width; x++)
                for (var c = 0; c < 3; c++)
                    if (Math.Abs(a[x * 4 + c] - b[x * 4 + c]) > 32)
                    {
                        count++;
                        break;
                    }
        }

        return count;
    }

    /// <summary>How many pixels are close to the colour (<paramref name="r" />, <paramref name="g" />, <paramref name="b" />).</summary>
    public static int Count(PixelBuffer image, int r, int g, int b)
    {
        var count = 0;
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
                if (Math.Abs(row[x * 4] - r) < 48 && Math.Abs(row[x * 4 + 1] - g) < 48 && Math.Abs(row[x * 4 + 2] - b) < 48)
                    count++;
        }

        return count;
    }

    /// <summary>The smallest rectangle holding every pixel darker than mid-grey, as (left, top, right, bottom), or null on a blank page.</summary>
    public static (int Left, int Top, int Right, int Bottom)? Ink(PixelBuffer image)
    {
        (int, int, int, int)? box = null;
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
            {
                if (row[x * 4] >= 128 && row[x * 4 + 1] >= 128 && row[x * 4 + 2] >= 128)
                    continue;
                box = box is var (l, t, r, b) ? (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y)) : (x, y, x, y);
            }
        }

        return box;
    }

    /// <summary>Resources naming fonts.</summary>
    public static PdfDictionary Fonts(params (string Name, PdfReference Font)[] fonts)
    {
        var names = new PdfDictionary();
        foreach (var (name, font) in fonts)
            names.Set(name, font);
        return new PdfDictionary().Set("Font", names);
    }

    /// <summary>One of the standard 14 by its name, not embedded, in WinAnsiEncoding unless told otherwise.</summary>
    public static PdfReference Standard(PdfFileWriter file, string baseFont, string? encoding = "WinAnsiEncoding")
    {
        var font = new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", baseFont);
        if (encoding is not null)
            font.Set("Encoding", encoding);
        return file.Write(font);
    }

    /// <summary>
    ///     A simple font in WinAnsiEncoding embedding <paramref name="program" /> under <paramref name="fileKey" />, with the
    ///     widths <paramref name="widthOf" /> gives each code from 32 to 255 in thousandths of an em.
    /// </summary>
    /// <remarks>A null <paramref name="program" /> leaves the font not embedded, described by its name and descriptor alone.</remarks>
    public static PdfReference Simple(PdfFileWriter file, string subtype, string fileKey, byte[]? program, Func<int, double> widthOf,
        Action<PdfDictionary>? fileEntries = null, string baseFont = "TestFont", int flags = 32)
    {
        var descriptorDictionary = new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", baseFont).Set("Flags", flags)
            .Set("FontBBox", PdfArray.OfNumbers(-200, -300, 1200, 1000)).Set("ItalicAngle", 0).Set("Ascent", 900).Set("Descent", -250)
            .Set("CapHeight", 700).Set("StemV", 80);
        if (program is not null)
        {
            var fileDictionary = new PdfDictionary();
            fileEntries?.Invoke(fileDictionary);
            descriptorDictionary.Set(fileKey, file.WriteStream(fileDictionary, program));
        }

        var descriptor = file.Write(descriptorDictionary);
        var widths = new double[224];
        for (var code = 32; code < 256; code++)
            widths[code - 32] = widthOf(code);
        return file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", subtype).Set("BaseFont", baseFont).Set("Encoding", "WinAnsiEncoding")
            .Set("FirstChar", 32).Set("LastChar", 255).Set("Widths", PdfArray.OfNumbers(widths)).Set("FontDescriptor", descriptor));
    }

    /// <summary>
    ///     A Type 0 font in Identity-H (or <paramref name="encoding" />) whose CIDFont embeds <paramref name="program" />, with
    ///     <paramref name="widthOf" /> giving each CID from 0 to <paramref name="lastCid" /> its width.
    /// </summary>
    public static PdfReference Composite(PdfFileWriter file, string cidSubtype, string fileKey, byte[] program, int lastCid, Func<int, double> widthOf,
        Action<PdfDictionary>? fileEntries = null, string encoding = "Identity-H", byte[]? cidToGidMap = null)
    {
        var fileDictionary = new PdfDictionary();
        fileEntries?.Invoke(fileDictionary);
        var stream = file.WriteStream(fileDictionary, program);
        var descriptor = file.Write(new PdfDictionary().Set("Type", "FontDescriptor").Set("FontName", "TestFont").Set("Flags", 32)
            .Set("FontBBox", PdfArray.OfNumbers(-200, -300, 1200, 1000)).Set("ItalicAngle", 0).Set("Ascent", 900).Set("Descent", -250)
            .Set("CapHeight", 700).Set("StemV", 80).Set(fileKey, stream));
        var widths = new double[lastCid + 1];
        for (var cid = 0; cid <= lastCid; cid++)
            widths[cid] = widthOf(cid);
        var cidFont = new PdfDictionary().Set("Type", "Font").Set("Subtype", cidSubtype).Set("BaseFont", "TestFont")
            .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0))
            .Set("FontDescriptor", descriptor).Set("W", new PdfArray().Add(0).Add(PdfArray.OfNumbers(widths)));
        if (cidToGidMap is not null)
            cidFont.Set("CIDToGIDMap", file.WriteStream(new PdfDictionary(), cidToGidMap));
        else if (cidSubtype == "CIDFontType2")
            cidFont.Set("CIDToGIDMap", "Identity");
        return file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "TestFont").Set("Encoding", encoding)
            .Set("DescendantFonts", new PdfArray().Add(file.Write(cidFont))));
    }

    /// <summary>The width in thousandths of an em a TrueType or OpenType font gives the glyph of a WinAnsi code's character.</summary>
    public static Func<int, double> WinAnsiWidths(byte[] font)
    {
        var parsed = TrueTypeFont.Parse(font);
        return code =>
        {
            var name = GlyphNames.WinAnsi[code];
            var text = name is null ? null : GlyphNames.ToText(name);
            return text is null ? 0 : parsed.AdvanceWidth(parsed.GlyphId(text[0])) * 1000.0 / parsed.UnitsPerEm;
        };
    }

    /// <summary>The width in thousandths of an em a TrueType or OpenType font gives a glyph id.</summary>
    public static Func<int, double> GlyphWidths(byte[] font)
    {
        var parsed = TrueTypeFont.Parse(font);
        return glyph => glyph < parsed.GlyphCount ? parsed.AdvanceWidth((ushort)glyph) * 1000.0 / parsed.UnitsPerEm : 0;
    }

    /// <summary>A string of two-byte codes, one per character, each the glyph id the font maps the character to.</summary>
    public static string GlyphHex(byte[] font, string text)
    {
        var parsed = TrueTypeFont.Parse(font);
        return "<" + string.Concat(text.Select(c => parsed.GlyphId(c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture))) + ">";
    }
}
