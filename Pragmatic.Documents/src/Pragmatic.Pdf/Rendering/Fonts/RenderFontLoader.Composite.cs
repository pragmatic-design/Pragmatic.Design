using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Fonts;

// Composite fonts (§9.7): the CMap, the descendant CIDFont, and the CID-to-glyph rule of its program.
internal static partial class RenderFontLoader
{
    private static CompositeFont LoadComposite(PdfDocumentReader reader, PdfDictionary font, bool embedded)
    {
        // A predefined CMap by name, or an embedded one; a name not predefined, or a stream past reading: identity.
        var encodingObject = reader.Resolve(font["Encoding"]);
        var encoding = encodingObject switch
        {
            PdfName name => CMap.Predefined(name.Value) ?? CMap.Identity,
            PdfStream stream => TryParseCMap(stream) ?? CMap.Identity,
            _ => CMap.Identity,
        };
        var vertical = encoding.Vertical;

        var descendant = reader.Get<PdfArray>(font, "DescendantFonts") is { Count: > 0 } descendants ? reader.Resolve(descendants[0]) as PdfDictionary : null;
        var descriptor = reader.Get<PdfDictionary>(descendant, "FontDescriptor");
        var widths = reader.Get<PdfArray>(descendant, "W") is { } w ? new CidWidths(reader, w) : null;
        var defaultWidth = (float)Number(reader, descendant, "DW", 1000) / 1000;
        var dw2 = reader.Get<PdfArray>(descendant, "DW2");
        var verticalOriginY = dw2 is { Count: 2 } && reader.Resolve(dw2[0]) is PdfNumber vy ? (float)vy.Value / 1000 : 0.88f;
        var verticalAdvance = dw2 is { Count: 2 } && reader.Resolve(dw2[1]) is PdfNumber w1 ? (float)w1.Value / 1000 : -1f;

        var program = Program(reader, descriptor, embedded);
        Func<int, int, int> glyphOfCid;
        switch (program)
        {
            case CffProgram cff:
                glyphOfCid = (cid, _) => cff.Font.GlyphByCid(cid);
                break;
            // A map stream is the file's own word on which glyph a CID is, whatever program the descendant embeds: §9.7.4.2
            // defines it for CIDFontType2, and a CIDFontType0 with an OpenType program that carries one is drawn through it
            // as MuPDF draws it.
            case TrueTypeProgram { Font.IsCff: true } when reader.Get<PdfStream>(descendant, "CIDToGIDMap") is { } mapStream:
                var openTypeMap = mapStream.Decode().ToArray();
                glyphOfCid = (cid, _) => GlyphInMap(openTypeMap, cid);
                break;
            case TrueTypeProgram { Font.IsCff: true } openType:
                glyphOfCid = (cid, _) => openType.Font.Cff.IsCidKeyed ? openType.Font.Cff.GlyphByCid(cid) : cid;
                break;
            case TrueTypeProgram:
                var map = reader.Get<PdfStream>(descendant, "CIDToGIDMap")?.Decode().ToArray();
                glyphOfCid = (cid, _) => map is null ? cid : GlyphInMap(map, cid);
                break;
            default:
                // Not embedded, or past reading: a substitute face, each code drawn as the text ToUnicode gives it.
                var flags = (int)Number(reader, descriptor, "Flags", 0);
                var baseFont = reader.Get<PdfName>(descendant, "BaseFont")?.Value ?? reader.Get<PdfName>(font, "BaseFont")?.Value;
                var substitute = SubstituteFonts.For(baseFont, flags, Number(reader, descriptor, "FontWeight", 400), Number(reader, descriptor, "ItalicAngle", 0));
                var toUnicode = reader.Get<PdfStream>(font, "ToUnicode") is { } unicodeStream ? TryParseCMap(unicodeStream) : null;
                program = substitute is null ? null : new TrueTypeProgram(substitute);
                glyphOfCid = (_, code) => substitute is not null && CodePointOfText(toUnicode?.ToText(code)) is >= 0 and var codePoint ? substitute.GlyphId(codePoint) : -1;
                break;
        }

        return new CompositeFont(program, encoding, glyphOfCid, widths, defaultWidth, (verticalOriginY, verticalAdvance)) { IsVertical = vertical };
    }

    // The glyph a CIDToGIDMap stream gives a CID, two big-endian bytes each; a CID past its end is glyph 0.
    private static int GlyphInMap(byte[] map, int cid) => cid >= 0 && cid * 2 + 1 < map.Length ? (map[cid * 2] << 8) | map[cid * 2 + 1] : 0;

    /// <summary>A CMap stream read, or null when it is damaged past reading. A limit is not damage, and goes up to the caller.</summary>
    private static CMap? TryParseCMap(PdfStream stream)
    {
        try
        {
            return CMap.Parse(stream.Decode().Span);
        }
        catch (PdfReadException)
        {
            return null;
        }
    }
}
