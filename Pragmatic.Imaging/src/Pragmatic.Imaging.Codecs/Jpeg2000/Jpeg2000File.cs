using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A JP2 file (ISO/IEC 15444-1 Annex I): the codestream its contiguous codestream box holds, and what its header box
///     says of the components: the colour specification, a palette and the mapping of components through it, and the
///     channel definitions that name colour and opacity.
/// </summary>
internal sealed class Jpeg2000File
{
    private static ReadOnlySpan<byte> Signature => [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    private int _method, _enumerated;
    private byte[]? _profile;
    private (int Entries, int[] Bits, bool[] Signed, int[][] Columns)? _palette;
    private (int Component, int Type, int Column)[]? _mapping;
    private (int Channel, int Type, int Association)[]? _channels;

    private Jpeg2000File(ReadOnlyMemory<byte> codestream) => Codestream = codestream;

    public ReadOnlyMemory<byte> Codestream { get; private set; }

    /// <summary>Whether <paramref name="data" /> starts with the JP2 signature box.</summary>
    public static bool IsFile(ReadOnlySpan<byte> data) => data.StartsWith(Signature);

    /// <exception cref="ImageDecodeException">The file's boxes are malformed or it holds no codestream.</exception>
    public static Jpeg2000File Read(ReadOnlyMemory<byte> data)
    {
        var file = new Jpeg2000File(default);
        var found = false;
        foreach (var (type, body) in Boxes(data, 0, data.Length))
        {
            if (type == "jp2h")
            {
                foreach (var (child, content) in Boxes(data, body.Start.Value, body.End.Value))
                    file.ReadHeaderBox(child, data.Span[content]);
            }
            else if (type == "jp2c" && !found)
            {
                file.Codestream = data[body];
                found = true;
            }
        }

        if (!found)
            throw new ImageDecodeException("JPEG 2000: the JP2 file holds no codestream box.");
        return file;
    }

    /// <summary>
    ///     The image with the file's description applied: the components mapped through the palette, put in colour order
    ///     with opacity last, and the colour space named.
    /// </summary>
    public Jpeg2000Image Apply(Jpeg2000Image image)
    {
        var components = image.Components.ToArray();
        if (_palette is { } palette)
            components = MapThroughPalette(components, palette);
        var opacity = -1;
        var premultiplied = false;
        if (_channels is { } channels)
            (components, opacity, premultiplied) = Order(components, channels);

        var space = _method switch
        {
            1 => _enumerated switch
            {
                16 => Jpeg2000ColourSpace.Srgb,
                17 => Jpeg2000ColourSpace.Greyscale,
                18 => Jpeg2000ColourSpace.Sycc,
                12 => Jpeg2000ColourSpace.Cmyk,
                _ => Jpeg2000ColourSpace.Other,
            },
            2 or 3 => Jpeg2000ColourSpace.IccProfile,
            _ => Jpeg2000ColourSpace.Unspecified,
        };
        return new Jpeg2000Image(image.Width, image.Height, components)
        {
            X0 = image.X0,
            Y0 = image.Y0,
            ColourSpace = space,
            EnumeratedColourSpace = _method == 1 ? _enumerated : 0,
            IccProfile = _profile,
            Opacity = opacity,
            IsPremultiplied = premultiplied,
        };
    }

    private void ReadHeaderBox(string type, ReadOnlySpan<byte> body)
    {
        switch (type)
        {
            // The first colour specification is the one a reader of the JP2 profile uses (I.5.3.3).
            case "colr" when _method == 0:
                if (body.Length < 3)
                    throw new ImageDecodeException("JPEG 2000: a colour specification box is shorter than its fields.");
                _method = body[0];
                if (_method == 1 && body.Length >= 7)
                    _enumerated = (int)BinaryPrimitives.ReadUInt32BigEndian(body[3..]);
                else if (_method is 2 or 3)
                    _profile = body[3..].ToArray();
                break;
            case "pclr":
                _palette = ReadPalette(body);
                break;
            case "cmap":
                if (body.Length % 4 != 0)
                    throw new ImageDecodeException("JPEG 2000: a component mapping box does not hold whole entries.");
                _mapping = new (int, int, int)[body.Length / 4];
                for (var i = 0; i < _mapping.Length; i++)
                    _mapping[i] = (BinaryPrimitives.ReadUInt16BigEndian(body[(4 * i)..]), body[4 * i + 2], body[4 * i + 3]);
                break;
            case "cdef":
                if (body.Length < 2 || body.Length < 2 + 6 * BinaryPrimitives.ReadUInt16BigEndian(body))
                    throw new ImageDecodeException("JPEG 2000: a channel definition box is shorter than its entries.");
                _channels = new (int, int, int)[BinaryPrimitives.ReadUInt16BigEndian(body)];
                for (var i = 0; i < _channels.Length; i++)
                {
                    var entry = body.Slice(2 + 6 * i, 6);
                    _channels[i] = (BinaryPrimitives.ReadUInt16BigEndian(entry), BinaryPrimitives.ReadUInt16BigEndian(entry[2..]),
                        BinaryPrimitives.ReadUInt16BigEndian(entry[4..]));
                }

                break;
        }
    }

    private static (int, int[], bool[], int[][]) ReadPalette(ReadOnlySpan<byte> body)
    {
        if (body.Length < 3)
            throw new ImageDecodeException("JPEG 2000: a palette box is shorter than its fields.");
        int entries = BinaryPrimitives.ReadUInt16BigEndian(body), columns = body[2];
        if (entries is 0 or > 1024 || columns == 0 || body.Length < 3 + columns)
            throw new ImageDecodeException($"JPEG 2000: a palette box declares {entries} entries of {columns} columns, past what I.5.3.4 allows.");
        var bits = new int[columns];
        var signed = new bool[columns];
        var width = 0;
        for (var c = 0; c < columns; c++)
        {
            bits[c] = (body[3 + c] & 0x7F) + 1;
            signed[c] = (body[3 + c] & 0x80) != 0;
            if (bits[c] > 30)
                throw new ImageDecodeException($"JPEG 2000: a palette column has {bits[c]} bits, past what this decoder holds.");
            width += (bits[c] + 7) / 8;
        }

        var position = 3 + columns;
        if (body.Length < position + entries * width)
            throw new ImageDecodeException("JPEG 2000: a palette box holds fewer entries than it declares.");
        var values = new int[columns][];
        for (var c = 0; c < columns; c++)
            values[c] = new int[entries];
        for (var e = 0; e < entries; e++)
        {
            for (var c = 0; c < columns; c++)
            {
                var bytes = (bits[c] + 7) / 8;
                var value = 0L;
                for (var b = 0; b < bytes; b++)
                    value = value << 8 | body[position++];
                // A signed entry is in two's complement over its bits.
                values[c][e] = signed[c] && (value & (1L << (bits[c] - 1))) != 0 ? (int)(value - (1L << bits[c])) : (int)value;
            }
        }

        return (entries, bits, signed, values);
    }

    // The component mapping (I.5.3.5): each channel a component as it is, or a component's samples as indices into one column.
    private Jpeg2000Component[] MapThroughPalette(Jpeg2000Component[] components, (int Entries, int[] Bits, bool[] Signed, int[][] Columns) palette)
    {
        var mapping = _mapping ?? throw new ImageDecodeException("JPEG 2000: the JP2 file has a palette and no component mapping box.");
        var mapped = new Jpeg2000Component[mapping.Length];
        for (var i = 0; i < mapping.Length; i++)
        {
            var (index, type, column) = mapping[i];
            if (index >= components.Length || (type == 1 && column >= palette.Columns.Length) || type > 1)
                throw new ImageDecodeException($"JPEG 2000: a component mapping names component {index} or palette column {column}, which the file does not have.");
            var source = components[index];
            if (type == 0)
            {
                mapped[i] = source;
                continue;
            }

            var samples = new int[source.Samples.Length];
            var values = palette.Columns[column];
            for (var s = 0; s < samples.Length; s++)
                samples[s] = values[Math.Clamp(source.Samples[s], 0, palette.Entries - 1)];
            var info = new Jpeg2000ComponentInfo(palette.Bits[column], palette.Signed[column], source.Dx, source.Dy);
            mapped[i] = new Jpeg2000Component(source.Width, source.Height, info, samples, source.X0, source.Y0);
        }

        return mapped;
    }

    // The channel definitions (I.5.3.6): colour channels in the order of their association, then those it leaves unnamed,
    // then opacity, last.
    private static (Jpeg2000Component[], int, bool) Order(Jpeg2000Component[] components, (int Channel, int Type, int Association)[] channels)
    {
        var colours = new SortedDictionary<int, Jpeg2000Component>();
        Jpeg2000Component? opacity = null;
        var premultiplied = false;
        var named = new HashSet<int>();
        foreach (var (channel, type, association) in channels)
        {
            if (channel >= components.Length || !named.Add(channel))
                throw new ImageDecodeException($"JPEG 2000: a channel definition names channel {channel} twice or past the {components.Length} the image has.");
            if (type == 0 && association is > 0 and < 65535)
                colours[association] = components[channel];
            else if (type is 1 or 2 && opacity is null)
                (opacity, premultiplied) = (components[channel], type == 2);
            else
                named.Remove(channel);
        }

        var ordered = new List<Jpeg2000Component>(colours.Values);
        for (var c = 0; c < components.Length; c++)
        {
            if (!named.Contains(c))
                ordered.Add(components[c]);
        }

        if (opacity is not null)
            ordered.Add(opacity);
        return ([.. ordered], opacity is null ? -1 : ordered.Count - 1, premultiplied);
    }

    /// <summary>
    ///     The size the image header box declares, or the codestream's when the bytes reach it first; the bytes may be the start
    ///     of the file, and a box they cut short is read as far as they go.
    /// </summary>
    /// <exception cref="ImageDecodeException">Neither the image header nor the codestream is within the bytes.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> data)
    {
        var position = 0;
        while (Box(data, position, data.Length, true, out var type, out var body))
        {
            if (type == "jp2h")
            {
                var child = body.Start.Value;
                while (Box(data, child, body.End.Value, true, out var childType, out var content))
                {
                    if (childType == "ihdr" && content.End.Value - content.Start.Value >= 8)
                    {
                        var height = BinaryPrimitives.ReadUInt32BigEndian(data[content.Start.Value..]);
                        var width = BinaryPrimitives.ReadUInt32BigEndian(data[(content.Start.Value + 4)..]);
                        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
                            throw new ImageDecodeException($"JPEG 2000: the image header box declares {width} x {height}.");
                        return ((int)width, (int)height);
                    }

                    child = content.End.Value;
                }
            }
            else if (type == "jp2c")
            {
                return Jpeg2000Decoder.Identify(data[body]);
            }

            position = body.End.Value;
        }

        throw new ImageDecodeException("JPEG 2000: the JP2 file has no image header box within the bytes read.");
    }

    // The boxes between start and end: each one's type and the range of its contents (I.4).
    private static IEnumerable<(string Type, Range Body)> Boxes(ReadOnlyMemory<byte> data, int start, int end)
    {
        var position = start;
        while (Box(data.Span, position, end, false, out var type, out var body))
        {
            yield return (type, body);
            position = body.End.Value;
        }
    }

    // The box at position, unless fewer than its header's bytes are left before end; a box that runs past end is malformed,
    // or cut to end when the bytes are only the start of the file.
    private static bool Box(ReadOnlySpan<byte> data, int position, int end, bool cut, out string type, out Range body)
    {
        type = "";
        body = default;
        if (position + 8 > end)
            return false;
        long length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
        type = System.Text.Encoding.ASCII.GetString(data.Slice(position + 4, 4));
        var header = 8;
        if (length == 1)
        {
            if (position + 16 > end)
                throw new ImageDecodeException("JPEG 2000: a box of the JP2 file ends inside its extended length.");
            length = (long)BinaryPrimitives.ReadUInt64BigEndian(data[(position + 8)..]);
            header = 16;
        }
        else if (length == 0)
        {
            length = end - position;
        }

        if (length > end - position && cut)
            length = end - position;
        if (length < header || length > end - position)
            throw new ImageDecodeException($"JPEG 2000: the box '{type}' at byte {position} runs past what holds it.");
        body = (position + header)..(int)(position + length);
        return true;
    }
}
