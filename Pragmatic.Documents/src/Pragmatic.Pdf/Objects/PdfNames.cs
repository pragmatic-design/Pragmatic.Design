using System.Collections.Frozen;

namespace Pragmatic.Pdf.Objects;

/// <summary>
///     One shared instance for each name the structure of a file repeats on every page and object: dictionary
///     keys, types, filters. A name is immutable and compared by value, so sharing it is invisible; reading and
///     copying a file then allocates nothing for them. The table is fixed: a file full of names of its own cannot
///     make it grow.
/// </summary>
internal static class PdfNames
{
    private static readonly FrozenDictionary<string, PdfName> Known = new[]
    {
        "Type", "Subtype", "Catalog", "Pages", "Page", "Kids", "Count", "Parent", "Resources", "MediaBox", "CropBox",
        "BleedBox", "TrimBox", "ArtBox", "Rotate", "Contents", "Annots", "Group", "Tabs", "StructParents", "Font",
        "XObject", "ExtGState", "ColorSpace", "Pattern", "Shading", "Properties", "ProcSet", "PDF", "Text", "ImageB",
        "ImageC", "ImageI", "Length", "Length1", "Length2", "Length3", "Filter", "DecodeParms", "FlateDecode",
        "DCTDecode", "ASCIIHexDecode", "ASCII85Decode", "LZWDecode", "RunLengthDecode", "Predictor", "Colors",
        "BitsPerComponent", "Columns", "Width", "Height", "Image", "Form", "BBox", "Matrix", "SMask", "Mask", "Decode",
        "Interpolate", "DeviceRGB", "DeviceGray", "DeviceCMYK", "ICCBased", "Indexed", "N", "Alternate", "BaseFont",
        "Encoding", "FirstChar", "LastChar", "Widths", "FontDescriptor", "ToUnicode", "DescendantFonts", "CIDSystemInfo",
        "Registry", "Ordering", "Supplement", "CIDToGIDMap", "Identity", "Identity-H", "W", "DW", "Type0", "Type1",
        "TrueType", "CIDFontType0", "CIDFontType2", "WinAnsiEncoding", "FontName", "FontFamily", "Flags", "FontBBox",
        "ItalicAngle", "Ascent", "Descent", "CapHeight", "XHeight", "StemV", "FontFile", "FontFile2", "FontFile3",
        "CharSet", "Annot", "Link", "Rect", "Border", "A", "S", "URI", "GoTo", "D", "Dest", "Dests", "Names", "XYZ",
        "Fit", "Outlines", "First", "Last", "Next", "Prev", "Title", "Info", "Producer", "Creator", "CreationDate",
        "ModDate", "Author", "Subject", "Keywords", "Metadata", "XML", "Lang", "PageMode", "PageLayout",
        "ViewerPreferences", "AcroForm", "Fields", "DR", "DA", "Q", "NeedAppearances", "P", "AP", "XRef", "ObjStm",
        "Root", "Size", "Index", "ID", "Encrypt", "Extends", "GS", "CA", "ca", "BM", "Normal", "SA", "LW", "Transparency",
        "CS", "I", "K",
    }.ToFrozenDictionary(name => name, name => new PdfName(name), StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, PdfName>.AlternateLookup<ReadOnlySpan<char>> ByChars = Known.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The shared instance of a known name, a new one otherwise.</summary>
    public static PdfName Of(string value) => Known.TryGetValue(value, out var known) ? known : new PdfName(value);

    /// <summary>The shared instance for a name read from a file as ASCII bytes with no escape; null when it is not a known name.</summary>
    public static PdfName? Find(ReadOnlySpan<byte> ascii)
    {
        if (ascii.Length > 32)
            return null;
        Span<char> chars = stackalloc char[ascii.Length];
        for (var i = 0; i < ascii.Length; i++)
        {
            if (ascii[i] >= 0x80)
                return null;
            chars[i] = (char)ascii[i];
        }

        return ByChars.TryGetValue(chars, out var known) ? known : null;
    }
}
