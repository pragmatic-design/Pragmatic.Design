using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     An ICC profile (ICC.1, versions 2 and 4): its header, and the matrix/TRC model of an RGB profile when it has one,
///     the three colorants (<c>rXYZ</c>, <c>gXYZ</c>, <c>bXYZ</c>, relative to the D50 connection space) and the three
///     tone curves (<c>rTRC</c>, <c>gTRC</c>, <c>bTRC</c>), and the tone curve of a grey profile (<c>kTRC</c>). A
///     profile of another model (LUT-based, CMYK) is read too, with neither.
/// </summary>
public sealed class IccProfile
{
    private const int HeaderSize = 128;

    private IccProfile(byte[] data, int majorVersion, string deviceClass, string colorSpace, string connectionSpace, IccMatrixShaper? matrixShaper,
        IccCurve? grayTrc)
    {
        Data = data;
        MajorVersion = majorVersion;
        DeviceClass = deviceClass;
        ColorSpace = colorSpace;
        ConnectionSpace = connectionSpace;
        MatrixShaper = matrixShaper;
        GrayTrc = grayTrc;
    }

    /// <summary>The profile's bytes, as read: what an encoder writes back.</summary>
    public byte[] Data { get; }

    public int MajorVersion { get; }

    /// <summary>The profile class: <c>mntr</c>, <c>scnr</c>, <c>prtr</c>, <c>spac</c>, and the others ICC defines.</summary>
    public string DeviceClass { get; }

    /// <summary>The data colour space, four characters, padded: <c>RGB </c>, <c>GRAY</c>, <c>CMYK</c>, ...</summary>
    public string ColorSpace { get; }

    /// <summary>The connection space: <c>XYZ </c> or <c>Lab </c>.</summary>
    public string ConnectionSpace { get; }

    /// <summary>The matrix/TRC model, when the profile is RGB and carries the six tags it needs; null otherwise.</summary>
    public IccMatrixShaper? MatrixShaper { get; }

    /// <summary>
    ///     The tone curve of a grey profile (<c>kTRC</c>), from the device's level to the luminance Y of the connection
    ///     space's grey axis; null when the profile is not grey or has no such curve.
    /// </summary>
    public IccCurve? GrayTrc { get; }

    /// <exception cref="ImageDecodeException">The bytes are not an ICC profile, or a tag it needs is malformed.</exception>
    public static IccProfile Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize + 4)
            throw new ImageDecodeException($"An ICC profile is at least {HeaderSize + 4} bytes; this one is {data.Length}.");
        if (!data.Slice(36, 4).SequenceEqual("acsp"u8))
            throw new ImageDecodeException("The bytes are not an ICC profile: no 'acsp' signature.");
        var declared = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (declared > data.Length || declared < HeaderSize + 4)
            throw new ImageDecodeException($"The ICC profile declares {declared} bytes and {data.Length} are there.");
        data = data[..(int)declared];

        var colorSpace = Signature(data[16..]);
        var tags = Tags(data);
        IccMatrixShaper? matrixShaper = null;
        if (colorSpace == "RGB " && tags.TryGetValue("rXYZ", out var r) && tags.TryGetValue("gXYZ", out var g) && tags.TryGetValue("bXYZ", out var b)
            && tags.TryGetValue("rTRC", out var rc) && tags.TryGetValue("gTRC", out var gc) && tags.TryGetValue("bTRC", out var bc))
        {
            // Read straight into the one array the model keeps: three temporaries joined would cost the heap whenever the
            // JIT does not inline Xyz and stack-allocate them, which changes with the shape of this method.
            var colorants = new float[9];
            Xyz(data, r, colorants);
            Xyz(data, g, colorants.AsSpan(3));
            Xyz(data, b, colorants.AsSpan(6));
            matrixShaper = new IccMatrixShaper(colorants, Curve(data, rc), Curve(data, gc), Curve(data, bc));
        }

        var grayTrc = colorSpace == "GRAY" && tags.TryGetValue("kTRC", out var k) ? Curve(data, k) : null;

        return new IccProfile(data.ToArray(), data[8], Signature(data[12..]), colorSpace, Signature(data[20..]), matrixShaper, grayTrc);
    }

    // The tag table: each signature with where its data sits.
    private static Dictionary<string, (int Offset, int Size)> Tags(ReadOnlySpan<byte> data)
    {
        var count = BinaryPrimitives.ReadUInt32BigEndian(data[HeaderSize..]);
        if (count > (uint)(data.Length - HeaderSize - 4) / 12)
            throw new ImageDecodeException($"The ICC profile lists {count} tags, more than its {data.Length} bytes hold.");
        var tags = new Dictionary<string, (int, int)>((int)count);
        for (var i = 0; i < count; i++)
        {
            var entry = data[(HeaderSize + 4 + i * 12)..];
            var offset = BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            var size = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            if (offset > data.Length || size > data.Length - offset)
                throw new ImageDecodeException($"An ICC tag runs past the end of the profile ({offset} + {size} of {data.Length}).");
            tags.TryAdd(Signature(entry), ((int)offset, (int)size));
        }

        return tags;
    }

    // An XYZType tag: three s15Fixed16 numbers after the type signature and four reserved bytes.
    private static void Xyz(ReadOnlySpan<byte> data, (int Offset, int Size) tag, Span<float> xyz)
    {
        var bytes = data.Slice(tag.Offset, tag.Size);
        if (bytes.Length < 20 || !bytes.StartsWith("XYZ "u8))
            throw new ImageDecodeException("An ICC colorant tag is not an XYZType of three numbers.");
        xyz[0] = S15Fixed16(bytes[8..]);
        xyz[1] = S15Fixed16(bytes[12..]);
        xyz[2] = S15Fixed16(bytes[16..]);
    }

    // A curveType ('curv': none, a u8Fixed8 gamma, or a table of u16) or a parametricCurveType ('para').
    private static IccCurve Curve(ReadOnlySpan<byte> data, (int Offset, int Size) tag)
    {
        var bytes = data.Slice(tag.Offset, tag.Size);
        if (bytes.Length < 12)
            throw new ImageDecodeException("An ICC curve tag is shorter than its header.");
        if (bytes.StartsWith("curv"u8))
        {
            var count = BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]);
            if (count > (uint)(bytes.Length - 12) / 2)
                throw new ImageDecodeException($"An ICC curve lists {count} entries, more than its tag holds.");
            if (count == 0)
                return IccCurve.Identity;
            if (count == 1)
                return IccCurve.Gamma(BinaryPrimitives.ReadUInt16BigEndian(bytes[12..]) / 256f);
            var samples = new float[count];
            for (var i = 0; i < count; i++)
                samples[i] = BinaryPrimitives.ReadUInt16BigEndian(bytes[(12 + i * 2)..]) / 65535f;
            return IccCurve.Table(samples);
        }

        if (bytes.StartsWith("para"u8))
        {
            int function = BinaryPrimitives.ReadUInt16BigEndian(bytes[8..]);
            int[] counts = [1, 3, 4, 5, 7];
            if (function > 4)
                throw new ImageDecodeException($"An ICC parametric curve names function {function}; ICC defines 0 to 4.");
            var parameters = new float[counts[function]];
            if (bytes.Length < 12 + parameters.Length * 4)
                throw new ImageDecodeException("An ICC parametric curve is shorter than its parameters.");
            for (var i = 0; i < parameters.Length; i++)
                parameters[i] = S15Fixed16(bytes[(12 + i * 4)..]);
            return IccCurve.Parametric(function, parameters);
        }

        throw new ImageDecodeException($"An ICC tone curve of type '{Signature(bytes)}' is not one of 'curv' or 'para'.");
    }

    private static float S15Fixed16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32BigEndian(bytes) / 65536f;

    private static string Signature(ReadOnlySpan<byte> bytes) => System.Text.Encoding.ASCII.GetString(bytes[..4]);
}
