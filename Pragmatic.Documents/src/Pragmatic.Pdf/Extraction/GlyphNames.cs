using System.Globalization;
using Pragmatic.Pdf.Extraction.Tables;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The predefined simple-font encodings of ISO 32000-1 Annex D (Standard, WinAnsi, MacRoman) as
///     code-to-glyph-name tables, and the glyph names they use mapped to Unicode, plus the
///     <c>uniXXXX</c> and <c>uXXXX[XX]</c> forms, then the Adobe Glyph List. A name outside these
///     (a <c>gXX</c> of a subset) has no text.
/// </summary>
internal static class GlyphNames
{
    private static readonly string[] Ascii =
    [
        "space", "exclam", "quotedbl", "numbersign", "dollar", "percent", "ampersand", "quotesingle", "parenleft", "parenright", "asterisk", "plus", "comma", "hyphen", "period", "slash",
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "colon", "semicolon", "less", "equal", "greater", "question",
        "at", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O",
        "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "bracketleft", "backslash", "bracketright", "asciicircum", "underscore",
        "grave", "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "o",
        "p", "q", "r", "s", "t", "u", "v", "w", "x", "y", "z", "braceleft", "bar", "braceright", "asciitilde",
    ];

    private static readonly string?[] WinAnsiHigh =
    [
        "Euro", "bullet", "quotesinglbase", "florin", "quotedblbase", "ellipsis", "dagger", "daggerdbl", "circumflex", "perthousand", "Scaron", "guilsinglleft", "OE", "bullet", "Zcaron", "bullet",
        "bullet", "quoteleft", "quoteright", "quotedblleft", "quotedblright", "bullet", "endash", "emdash", "tilde", "trademark", "scaron", "guilsinglright", "oe", "bullet", "zcaron", "Ydieresis",
        "space", "exclamdown", "cent", "sterling", "currency", "yen", "brokenbar", "section", "dieresis", "copyright", "ordfeminine", "guillemotleft", "logicalnot", "hyphen", "registered", "macron",
        "degree", "plusminus", "twosuperior", "threesuperior", "acute", "mu", "paragraph", "periodcentered", "cedilla", "onesuperior", "ordmasculine", "guillemotright", "onequarter", "onehalf", "threequarters", "questiondown",
        "Agrave", "Aacute", "Acircumflex", "Atilde", "Adieresis", "Aring", "AE", "Ccedilla", "Egrave", "Eacute", "Ecircumflex", "Edieresis", "Igrave", "Iacute", "Icircumflex", "Idieresis",
        "Eth", "Ntilde", "Ograve", "Oacute", "Ocircumflex", "Otilde", "Odieresis", "multiply", "Oslash", "Ugrave", "Uacute", "Ucircumflex", "Udieresis", "Yacute", "Thorn", "germandbls",
        "agrave", "aacute", "acircumflex", "atilde", "adieresis", "aring", "ae", "ccedilla", "egrave", "eacute", "ecircumflex", "edieresis", "igrave", "iacute", "icircumflex", "idieresis",
        "eth", "ntilde", "ograve", "oacute", "ocircumflex", "otilde", "odieresis", "divide", "oslash", "ugrave", "uacute", "ucircumflex", "udieresis", "yacute", "thorn", "ydieresis",
    ];

    private static readonly string?[] MacRomanHigh =
    [
        "Adieresis", "Aring", "Ccedilla", "Eacute", "Ntilde", "Odieresis", "Udieresis", "aacute", "agrave", "acircumflex", "adieresis", "atilde", "aring", "ccedilla", "eacute", "egrave",
        "ecircumflex", "edieresis", "iacute", "igrave", "icircumflex", "idieresis", "ntilde", "oacute", "ograve", "ocircumflex", "odieresis", "otilde", "uacute", "ugrave", "ucircumflex", "udieresis",
        "dagger", "degree", "cent", "sterling", "section", "bullet", "paragraph", "germandbls", "registered", "copyright", "trademark", "acute", "dieresis", "notequal", "AE", "Oslash",
        "infinity", "plusminus", "lessequal", "greaterequal", "yen", "mu", "partialdiff", "summation", "product", "pi", "integral", "ordfeminine", "ordmasculine", "Omega", "ae", "oslash",
        "questiondown", "exclamdown", "logicalnot", "radical", "florin", "approxequal", "Delta", "guillemotleft", "guillemotright", "ellipsis", "space", "Agrave", "Atilde", "Otilde", "OE", "oe",
        "endash", "emdash", "quotedblleft", "quotedblright", "quoteleft", "quoteright", "divide", "lozenge", "ydieresis", "Ydieresis", "fraction", "currency", "guilsinglleft", "guilsinglright", "fi", "fl",
        "daggerdbl", "periodcentered", "quotesinglbase", "quotedblbase", "perthousand", "Acircumflex", "Ecircumflex", "Aacute", "Edieresis", "Egrave", "Iacute", "Icircumflex", "Idieresis", "Igrave", "Oacute", "Ocircumflex",
        "apple", "Ograve", "Uacute", "Ucircumflex", "Ugrave", "dotlessi", "circumflex", "tilde", "macron", "breve", "dotaccent", "ring", "cedilla", "hungarumlaut", "ogonek", "caron",
    ];

    /// <summary>StandardEncoding's codes 161 and up, where it differs from the others (null where undefined).</summary>
    private static readonly (int Code, string Name)[] StandardHigh =
    [
        (161, "exclamdown"), (162, "cent"), (163, "sterling"), (164, "fraction"), (165, "yen"), (166, "florin"), (167, "section"), (168, "currency"),
        (169, "quotesingle"), (170, "quotedblleft"), (171, "guillemotleft"), (172, "guilsinglleft"), (173, "guilsinglright"), (174, "fi"), (175, "fl"),
        (177, "endash"), (178, "dagger"), (179, "daggerdbl"), (180, "periodcentered"), (182, "paragraph"), (183, "bullet"), (184, "quotesinglbase"),
        (185, "quotedblbase"), (186, "quotedblright"), (187, "guillemotright"), (188, "ellipsis"), (189, "perthousand"), (191, "questiondown"),
        (193, "grave"), (194, "acute"), (195, "circumflex"), (196, "tilde"), (197, "macron"), (198, "breve"), (199, "dotaccent"), (200, "dieresis"),
        (202, "ring"), (203, "cedilla"), (205, "hungarumlaut"), (206, "ogonek"), (207, "caron"), (208, "emdash"),
        (225, "AE"), (227, "ordfeminine"), (232, "Lslash"), (233, "Oslash"), (234, "OE"), (235, "ordmasculine"),
        (241, "ae"), (245, "dotlessi"), (248, "lslash"), (249, "oslash"), (250, "oe"), (251, "germandbls"),
    ];

    /// <summary>Names whose code point is not read off the ASCII or Latin-1 tables.</summary>
    private static readonly (string Name, int CodePoint)[] Extra =
    [
        ("Euro", 0x20AC), ("bullet", 0x2022), ("quotesinglbase", 0x201A), ("florin", 0x0192), ("quotedblbase", 0x201E), ("ellipsis", 0x2026), ("dagger", 0x2020), ("daggerdbl", 0x2021),
        ("circumflex", 0x02C6), ("perthousand", 0x2030), ("Scaron", 0x0160), ("guilsinglleft", 0x2039), ("OE", 0x0152), ("Zcaron", 0x017D), ("quoteleft", 0x2018), ("quoteright", 0x2019),
        ("quotedblleft", 0x201C), ("quotedblright", 0x201D), ("endash", 0x2013), ("emdash", 0x2014), ("tilde", 0x02DC), ("trademark", 0x2122), ("scaron", 0x0161), ("guilsinglright", 0x203A),
        ("oe", 0x0153), ("zcaron", 0x017E), ("Ydieresis", 0x0178), ("fraction", 0x2044), ("fi", 0xFB01), ("fl", 0xFB02), ("notequal", 0x2260), ("infinity", 0x221E), ("lessequal", 0x2264),
        ("greaterequal", 0x2265), ("partialdiff", 0x2202), ("summation", 0x2211), ("product", 0x220F), ("pi", 0x03C0), ("integral", 0x222B), ("Omega", 0x03A9), ("radical", 0x221A),
        ("approxequal", 0x2248), ("Delta", 0x2206), ("lozenge", 0x25CA), ("apple", 0xF8FF), ("dotlessi", 0x0131), ("breve", 0x02D8), ("dotaccent", 0x02D9), ("ring", 0x02DA),
        ("hungarumlaut", 0x02DD), ("ogonek", 0x02DB), ("caron", 0x02C7), ("Lslash", 0x0141), ("lslash", 0x0142), ("nbspace", 0x00A0), ("sfthyphen", 0x00AD), ("middot", 0x00B7),
        ("minus", 0x2212), ("ffi", 0xFB03), ("ffl", 0xFB04), ("ff", 0xFB00), ("Zcaronsmall", 0xF6FF), ("fraction", 0x2044), ("mu", 0x00B5), ("Omegagreek", 0x03A9), ("Deltagreek", 0x0394),
    ];

    public static readonly string?[] Standard = BuildStandard();
    public static readonly string?[] WinAnsi = Build(WinAnsiHigh, 128);
    public static readonly string?[] MacRoman = Build(MacRomanHigh, 128);

    private static readonly Dictionary<string, string> Unicode = BuildUnicode();

    private static string?[] Build(string?[] high, int from)
    {
        var table = new string?[256];
        Ascii.CopyTo(table, 32);
        high.CopyTo(table, from);
        return table;
    }

    private static string?[] BuildStandard()
    {
        var table = new string?[256];
        Ascii.CopyTo(table, 32);
        table[39] = "quoteright";
        table[96] = "quoteleft";
        foreach (var (code, name) in StandardHigh)
            table[code] = name;
        return table;
    }

    private static Dictionary<string, string> BuildUnicode()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < Ascii.Length; i++)
            map[Ascii[i]] = ((char)(32 + i)).ToString();
        for (var code = 160; code < 256; code++)
        {
            if (WinAnsiHigh[code - 128] is { } name)
                map.TryAdd(name, ((char)code).ToString());
        }

        foreach (var (name, codePoint) in Extra)
            map[name] = char.ConvertFromUtf32(codePoint);
        return map;
    }

    /// <summary>The text a glyph name stands for, or null when the name says nothing about it.</summary>
    public static string? ToText(string name)
    {
        if (Unicode.TryGetValue(name, out var text))
            return text;

        // uniXXXX (one or more 4-digit groups), uXXXX to uXXXXXX.
        if (name.Length >= 7 && name.StartsWith("uni", StringComparison.Ordinal) && (name.Length - 3) % 4 == 0)
        {
            var result = "";
            for (var i = 3; i < name.Length; i += 4)
            {
                if (!int.TryParse(name.AsSpan(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var unit))
                    return null;
                result += (char)unit;
            }

            return result;
        }

        if (name.Length is >= 5 and <= 7 && name[0] == 'u' && int.TryParse(name.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codePoint) && codePoint <= 0x10FFFF)
            return char.ConvertFromUtf32(codePoint);
        if (AdobeGlyphList.ToText(name) is { } listed)
            return listed;

        // A name with a suffix (a.sc, one.oldstyle): the base name's text.
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 ? ToText(name[..dot]) : null;
    }
}
