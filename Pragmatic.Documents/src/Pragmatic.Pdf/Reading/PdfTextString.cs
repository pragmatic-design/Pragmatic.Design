using System.Text;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     A text string as ISO 32000-2 §7.9.2.2 defines it: UTF-16BE after the byte order mark FE FF, UTF-8 after EF BB BF,
///     PDFDocEncoding otherwise. PDFDocEncoding is Latin-1 except for the bytes Annex D gives other characters to.
/// </summary>
internal static class PdfTextString
{
    // Annex D: 0x18–0x1F are spacing accents; 0x80–0xA0 typographic characters, 0x9F undefined.
    private static readonly char[] Low = ['˘', 'ˇ', 'ˆ', '˙', '˝', '˛', '˚', '˜'];

    private static readonly char[] High =
    [
        '•', '†', '‡', '…', '—', '–', 'ƒ', '⁄',
        '‹', '›', '−', '‰', '„', '“', '”', '‘',
        '’', '‚', '™', 'ﬁ', 'ﬂ', 'Ł', 'Œ', 'Š',
        'Ÿ', 'Ž', 'ı', 'ł', 'œ', 'š', 'ž', '�',
        '€',
    ];

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes[2..(2 + (bytes.Length - 2) / 2 * 2)]);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes[3..]);

        return string.Create(bytes.Length, bytes.ToArray(), static (chars, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var b = source[i];
                chars[i] = b switch
                {
                    >= 0x18 and <= 0x1F => Low[b - 0x18],
                    >= 0x80 and <= 0xA0 => High[b - 0x80],
                    0xAD => '�', // undefined in PDFDocEncoding
                    _ => (char)b,
                };
            }
        });
    }
}
