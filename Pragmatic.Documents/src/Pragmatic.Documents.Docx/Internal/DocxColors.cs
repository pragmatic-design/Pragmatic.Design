using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Docx.Internal;

/// <summary>A model colour as WordprocessingML writes one: six hexadecimal digits, since a document holds RGB only.</summary>
internal static class DocxColors
{
    /// <summary>
    ///     The value of a colour attribute: a CMYK or spot colour as the RGB <see cref="DocumentColor" /> converts it to, anything
    ///     else as written, without its <c>#</c>.
    /// </summary>
    public static string Value(string color)
        => DocumentColor.TryParse(color, out var parsed) && parsed.Kind != DocumentColorKind.Rgb ? parsed.ToRgbHex() : color.TrimStart('#');
}
