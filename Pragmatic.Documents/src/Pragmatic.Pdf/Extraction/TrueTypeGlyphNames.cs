using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Extraction.Tables;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The glyph names of a TrueType program's <c>post</c> table: format 1, the 258 standard Macintosh names in order, and
///     format 2, an index per glyph into those names or into the Pascal strings that follow. Formats 2.5 (deprecated) and 3
///     (no names) give none.
/// </summary>
internal static class TrueTypeGlyphNames
{
    private static readonly Lazy<string[]> Macintosh = new(() => MacintoshGlyphOrderTable.Names.Split(' '));

    /// <summary>The standard Macintosh name of glyph <paramref name="glyph" />, or null past the 258.</summary>
    public static string? Standard(int glyph) => glyph >= 0 && glyph < Macintosh.Value.Length ? Macintosh.Value[glyph] : null;

    /// <summary>The name of each glyph, null where the table names none; null when it names no glyph at all.</summary>
    public static string?[]? Read(TrueTypeFont font)
    {
        if (!font.TryGetTable("post", out var post) || post.Length < 32)
            return null;
        var version = BinaryPrimitives.ReadUInt32BigEndian(post);
        var standard = Macintosh.Value;
        if (version == 0x00010000)
        {
            var names = new string?[Math.Min((int)font.GlyphCount, standard.Length)];
            Array.Copy(standard, names, names.Length);
            return names;
        }

        if (version != 0x00020000 || post.Length < 34)
            return null;
        var count = BinaryPrimitives.ReadUInt16BigEndian(post[32..]);
        var indices = post.Slice(34, Math.Min(count * 2, post.Length - 34));
        var pascal = new List<string>();
        for (var position = 34 + indices.Length; position < post.Length;)
        {
            int length = post[position];
            if (position + 1 + length > post.Length)
                break;
            pascal.Add(System.Text.Encoding.ASCII.GetString(post.Slice(position + 1, length)));
            position += 1 + length;
        }

        var result = new string?[indices.Length / 2];
        for (var glyph = 0; glyph < result.Length; glyph++)
        {
            var index = BinaryPrimitives.ReadUInt16BigEndian(indices[(glyph * 2)..]);
            result[glyph] = index < standard.Length ? standard[index] : index - standard.Length < pascal.Count ? pascal[index - standard.Length] : null;
        }

        return result;
    }
}
