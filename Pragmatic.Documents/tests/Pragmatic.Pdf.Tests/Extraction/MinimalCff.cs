using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     A bare CFF program (Adobe TN 5176) of empty glyphs with a custom encoding: just the tables that name glyphs by code,
///     for tests of what a reader takes from a program's own encoding. Every offset is a five-byte integer so the Top DICT
///     has the same size whatever it points at.
/// </summary>
internal static class MinimalCff
{
    /// <param name="glyphs">The glyphs after .notdef, each with the code the encoding gives it and its name.</param>
    public static byte[] Build(params (byte Code, string Name)[] glyphs)
    {
        var strings = Index(glyphs.Select(g => Encoding.ASCII.GetBytes(g.Name)).ToArray());
        var names = Index([Encoding.ASCII.GetBytes("Minimal")]);
        var charStrings = Index([.. Enumerable.Repeat(new byte[] { 14 }, glyphs.Length + 1)]); // endchar
        var charset = new List<byte> { 0 };
        for (var i = 0; i < glyphs.Length; i++)
            charset.AddRange([(byte)((391 + i) >> 8), (byte)(391 + i)]); // custom strings start at SID 391
        var encoding = new List<byte> { 0, (byte)glyphs.Length };
        encoding.AddRange(glyphs.Select(g => g.Code));

        const int topDictSize = 6 * 3 + 11;
        var topIndexSize = 2 + 1 + 2 * 2 + topDictSize; // one item, two-byte offsets
        var charsetAt = 4 + names.Length + topIndexSize + strings.Length + 2;
        var encodingAt = charsetAt + charset.Count;
        var charStringsAt = encodingAt + encoding.Count;
        var privateAt = charStringsAt + charStrings.Length;

        var top = new List<byte>();
        Operand(top, charsetAt);
        top.Add(15);
        Operand(top, encodingAt);
        top.Add(16);
        Operand(top, charStringsAt);
        top.Add(17);
        Operand(top, 0);
        Operand(top, privateAt);
        top.Add(18);

        var output = new List<byte> { 1, 0, 4, 1 };
        output.AddRange(names);
        output.AddRange(Index([top.ToArray()]));
        output.AddRange(strings);
        output.AddRange([0, 0]); // no global subroutines
        output.AddRange(charset);
        output.AddRange(encoding);
        output.AddRange(charStrings);
        return output.ToArray();
    }

    private static void Operand(List<byte> dict, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        dict.Add(29);
        dict.AddRange(bytes.ToArray());
    }

    private static byte[] Index(byte[][] items)
    {
        if (items.Length == 0)
            return [0, 0];
        // count, offSize 2, then count + 1 offsets from 1, then the data.
        var index = new List<byte> { (byte)(items.Length >> 8), (byte)items.Length, 2, 0, 1 };
        var offset = 1;
        foreach (var item in items)
        {
            offset += item.Length;
            index.AddRange([(byte)(offset >> 8), (byte)offset]);
        }

        foreach (var item in items)
            index.AddRange(item);
        return index.ToArray();
    }
}
