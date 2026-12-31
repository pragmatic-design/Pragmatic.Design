using System.Collections.Concurrent;
using System.IO.Compression;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     One of the tables scripts/pdf-cmap-tables.mjs writes from Adobe's cmap-resources: a predefined CMap's codespace
///     ranges, writing mode and the CMap it uses, and its mappings as sorted runs of consecutive keys with consecutive values;
///     or a character collection's CID to Unicode map in the same shape. Loaded once per name from the assembly's resources.
/// </summary>
internal sealed class CMapRuns
{
    private static readonly ConcurrentDictionary<string, CMapRuns?> Loaded = new(StringComparer.Ordinal);

    private readonly int[] _lows;
    private readonly int[] _highs;
    private readonly int[] _values;

    private CMapRuns(bool vertical, string? uses, (int Bytes, uint Low, uint High)[] codespaces, int[] lows, int[] highs, int[] values)
    {
        Vertical = vertical;
        Uses = uses;
        Codespaces = codespaces;
        _lows = lows;
        _highs = highs;
        _values = values;
    }

    public bool Vertical { get; }

    /// <summary>The predefined CMap this one is built on (<c>usecmap</c>), or null.</summary>
    public string? Uses { get; }

    public (int Bytes, uint Low, uint High)[] Codespaces { get; }

    /// <summary>The table of that name, or null when the assembly ships none.</summary>
    public static CMapRuns? Load(string name) => Loaded.GetOrAdd(name, Read);

    /// <summary>The value <paramref name="key" /> maps to, or -1.</summary>
    public int Find(int key)
    {
        int low = 0, high = _lows.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            if (key < _lows[middle])
                high = middle - 1;
            else if (key > _highs[middle])
                low = middle + 1;
            else
                return _values[middle] + (key - _lows[middle]);
        }

        return -1;
    }

    private static CMapRuns? Read(string name)
    {
        // Names come from files: only what looks like a CMap name reaches the resource lookup.
        if (name.Length is 0 or > 64 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            return null;
        using var resource = typeof(CMapRuns).Assembly.GetManifestResourceStream("Pragmatic.Pdf.Extraction.CMaps." + name + ".bin");
        if (resource is null)
            return null;
        using var inflated = new DeflateStream(resource, CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        inflated.CopyTo(buffer);
        var data = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);

        var position = 0;
        if (data[position++] != 1)
            throw new InvalidOperationException($"The CMap table {name} has a format this version does not read.");
        var vertical = data[position++] == 1;
        var usesLength = (int)Next(data, ref position);
        string? uses = null;
        if (usesLength > 0)
        {
            uses = System.Text.Encoding.ASCII.GetString(data.Slice(position, usesLength));
            position += usesLength;
        }

        var codespaces = new (int Bytes, uint Low, uint High)[Next(data, ref position)];
        for (var i = 0; i < codespaces.Length; i++)
        {
            int bytes = data[position++];
            codespaces[i] = (bytes, Next(data, ref position), Next(data, ref position));
        }

        var count = (int)Next(data, ref position);
        var lows = new int[count];
        var highs = new int[count];
        var values = new int[count];
        int end = -1, previous = 0;
        for (var i = 0; i < count; i++)
        {
            lows[i] = end + 1 + (int)Next(data, ref position);
            highs[i] = lows[i] + (int)Next(data, ref position);
            var delta = Next(data, ref position);
            values[i] = previous + ((delta & 1) == 0 ? (int)(delta >> 1) : -(int)(delta >> 1) - 1);
            end = highs[i];
            previous = values[i];
        }

        return new CMapRuns(vertical, uses, codespaces, lows, highs, values);
    }

    private static uint Next(ReadOnlySpan<byte> data, ref int position)
    {
        uint value = 0;
        var shift = 0;
        byte b;
        do
        {
            b = data[position++];
            value |= (uint)(b & 0x7F) << shift;
            shift += 7;
        } while ((b & 0x80) != 0);

        return value;
    }
}
