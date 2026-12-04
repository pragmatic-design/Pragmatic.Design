namespace Pragmatic.Imaging.Codecs.Barcodes;

/// <summary>
///     The data of a QR code split into numeric, alphanumeric and byte segments, in the fewest bits: what Annex J of
///     ISO/IEC 18004 aims at, found exactly. Each byte is placed in a state, a mode and how far into that mode's group
///     (three digits, two alphanumeric characters) it falls, and the cheapest path of states through the data is the
///     split; a segment starts wherever the mode changes. Kanji mode is not used.
/// </summary>
internal static class QrSegments
{
    internal enum Mode
    {
        Numeric,
        Alphanumeric,
        Byte,
    }

    private const string AlphanumericSet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    // The states, each a mode and how many of its group's characters the last byte completes: a digit that is the
    // first, second or third of its group, an alphanumeric character that is the first or second of its pair, a byte.
    private static readonly Mode[] StateMode = [Mode.Numeric, Mode.Numeric, Mode.Numeric, Mode.Alphanumeric, Mode.Alphanumeric, Mode.Byte];

    // The bits a byte adds in each state when the one before was in the same segment: a group of digits is 4, 7 and 10
    // bits, a pair of alphanumeric characters 6 and 11.
    private static readonly int[] Continued = [4, 3, 3, 6, 5, 8];

    // The state of the byte before, in the same segment: a group starts after the last of the one before it.
    private static readonly int[] Previous = [2, 0, 1, 4, 3, 5];

    // The bits a byte adds when it starts a segment, before the segment's header: the first of its group.
    private static readonly int[] Started = [4, -1, -1, 6, -1, 8];

    /// <summary>The bits of the character count, by mode and by the versions' class (1 to 9, 10 to 26, 27 to 40).</summary>
    public static int CountBits(Mode mode, int versionClass) => (mode, versionClass) switch
    {
        (Mode.Numeric, 0) => 10,
        (Mode.Numeric, 1) => 12,
        (Mode.Numeric, _) => 14,
        (Mode.Alphanumeric, 0) => 9,
        (Mode.Alphanumeric, 1) => 11,
        (Mode.Alphanumeric, _) => 13,
        (_, 0) => 8,
        _ => 16,
    };

    public static int VersionClass(int version) => version <= 9 ? 0 : version <= 26 ? 1 : 2;

    /// <summary>The segments, each a mode, its first byte and its length, that write the data in the fewest bits for the class; and those bits.</summary>
    public static ((Mode Mode, int Start, int Length)[] Segments, int Bits) Split(ReadOnlySpan<byte> data, int versionClass)
    {
        if (data.IsEmpty)
            return ([(Mode.Byte, 0, 0)], 4 + CountBits(Mode.Byte, versionClass));

        var n = data.Length;
        var cost = new int[n * 6];
        var from = new sbyte[n * 6];
        Array.Fill(cost, int.MaxValue);
        for (var i = 0; i < n; i++)
        {
            for (var state = 0; state < 6; state++)
            {
                var mode = StateMode[state];
                if (!Holds(mode, data[i]))
                    continue;
                var best = int.MaxValue;
                var bestFrom = -1;
                if (i > 0 && cost[(i - 1) * 6 + Previous[state]] is var before && before != int.MaxValue)
                    (best, bestFrom) = (before + Continued[state], Previous[state]);
                if (Started[state] >= 0)
                {
                    var header = 4 + CountBits(mode, versionClass) + Started[state];
                    if (i == 0)
                    {
                        if (header < best)
                            (best, bestFrom) = (header, -1);
                    }
                    else
                    {
                        // A new segment follows a byte in any other mode.
                        for (var other = 0; other < 6; other++)
                        {
                            var previous = cost[(i - 1) * 6 + other];
                            if (StateMode[other] != mode && previous != int.MaxValue && previous + header < best)
                                (best, bestFrom) = (previous + header, other);
                        }
                    }
                }

                cost[i * 6 + state] = best;
                from[i * 6 + state] = (sbyte)bestFrom;
            }
        }

        var last = 0;
        for (var state = 1; state < 6; state++)
        {
            if (cost[(n - 1) * 6 + state] < cost[(n - 1) * 6 + last])
                last = state;
        }

        var bits = cost[(n - 1) * 6 + last];
        var modes = new Mode[n];
        for (int i = n - 1, state = last; i >= 0; state = from[i * 6 + state], i--)
            modes[i] = StateMode[state];

        var segments = new List<(Mode, int, int)>();
        for (var start = 0; start < n;)
        {
            var end = start + 1;
            while (end < n && modes[end] == modes[start])
                end++;
            segments.Add((modes[start], start, end - start));
            start = end;
        }

        return ([.. segments], bits);
    }

    /// <summary>Appends each segment: its mode indicator, its character count, then its data.</summary>
    public static void Write(QrBitBuffer bits, ReadOnlySpan<byte> data, (Mode Mode, int Start, int Length)[] segments, int versionClass)
    {
        foreach (var (mode, start, length) in segments)
        {
            var segment = data.Slice(start, length);
            bits.Append(mode switch { Mode.Numeric => 0b0001, Mode.Alphanumeric => 0b0010, _ => 0b0100 }, 4);
            bits.Append(length, CountBits(mode, versionClass));
            switch (mode)
            {
                case Mode.Numeric:
                    for (var i = 0; i < length; i += 3)
                    {
                        var group = Math.Min(3, length - i);
                        var value = 0;
                        for (var j = 0; j < group; j++)
                            value = value * 10 + segment[i + j] - '0';
                        bits.Append(value, group * 3 + 1);
                    }

                    break;
                case Mode.Alphanumeric:
                    for (var i = 0; i < length; i += 2)
                    {
                        if (i + 1 < length)
                            bits.Append(AlphanumericSet.IndexOf((char)segment[i]) * 45 + AlphanumericSet.IndexOf((char)segment[i + 1]), 11);
                        else
                            bits.Append(AlphanumericSet.IndexOf((char)segment[i]), 6);
                    }

                    break;
                default:
                    foreach (var b in segment)
                        bits.Append(b, 8);
                    break;
            }
        }
    }

    private static bool Holds(Mode mode, byte b) => mode switch
    {
        Mode.Numeric => b is >= (byte)'0' and <= (byte)'9',
        Mode.Alphanumeric => AlphanumericSet.Contains((char)b, StringComparison.Ordinal),
        _ => true,
    };
}
