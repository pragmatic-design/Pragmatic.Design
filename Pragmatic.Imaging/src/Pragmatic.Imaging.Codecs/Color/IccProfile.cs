using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     An ICC profile (ICC.1, versions 2 and 4): its header, and the matrix/TRC model of an RGB profile when it has one,
///     the three colorants (<c>rXYZ</c>, <c>gXYZ</c>, <c>bXYZ</c>, relative to the D50 connection space) and the three
///     tone curves (<c>rTRC</c>, <c>gTRC</c>, <c>bTRC</c>), the lookup table of an RGB or CMYK profile (<c>A2B1</c> or
///     <c>A2B0</c>), and the tone curve of a grey profile (<c>kTRC</c>). A profile of another model is read too, with none
///     of them.
/// </summary>
public sealed class IccProfile
{
    private const int HeaderSize = 128;

    private IccProfile(byte[] data, int majorVersion, string deviceClass, string colorSpace, string connectionSpace, IccMatrixShaper? matrixShaper,
        IccCurve? grayTrc, IccLut? deviceToPcs)
    {
        DeviceToPcs = deviceToPcs;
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

    /// <summary>
    ///     The lookup-table transform of an RGB or CMYK profile for the relative colorimetric intent: its <c>A2B1</c> tag, or its
    ///     <c>A2B0</c> when it has no <c>A2B1</c>, as LittleCMS falls back; null when it has neither. A profile with both
    ///     a table and a matrix/TRC model converts through the table, as LittleCMS does.
    /// </summary>
    internal IccLut? DeviceToPcs { get; }

    /// <summary>Whether the profile converts through a lookup table (<see cref="DeviceToPcs" />).</summary>
    public bool HasLookupTable => DeviceToPcs is not null;

    // The tag each intent reads, as LittleCMS's Device2PCS16 table gives it: absolute uses the relative table.
    private static readonly string[] IntentTags = ["A2B0", "A2B1", "A2B2", "A2B1"];

    /// <summary>
    ///     The lookup table for <paramref name="intent" />: its own tag, or <c>A2B0</c> when the profile has no such tag, as
    ///     LittleCMS falls back; null when the profile has no table. The relative table is read with the profile, the
    ///     others from <see cref="Data" /> when asked for, so a profile that is never converted with them costs nothing.
    /// </summary>
    internal IccLut? Table(IccRenderingIntent intent)
    {
        if (DeviceToPcs is null || intent is IccRenderingIntent.RelativeColorimetric or IccRenderingIntent.AbsoluteColorimetric)
            return DeviceToPcs;
        var tags = Tags(Data);
        return tags.TryGetValue(IntentTags[(int)intent], out var tag) || tags.TryGetValue("A2B0", out tag)
            ? IccLutReader.Read(Data.AsSpan(tag.Offset, tag.Size), ConnectionSpace == "Lab ")
            : null;
    }

    /// <summary>
    ///     The perceptual connection-space-to-device table of a CMYK profile, its <c>B2A0</c> tag, read from <see cref="Data" />
    ///     when asked for; null when the profile is not CMYK or has no such tag.
    /// </summary>
    /// <exception cref="ImageDecodeException">The tag is not a table of three inputs and four outputs, or is malformed.</exception>
    internal IccPcsToDevice? PerceptualPcsToDevice() =>
        ColorSpace == "CMYK" && Tags(Data).TryGetValue("B2A0", out var tag)
            ? IccLutReader.ReadPcsToDevice(Data.AsSpan(tag.Offset, tag.Size), ConnectionSpace == "Lab ", 4)
            : null;

    /// <summary>Whether the profile has the table of <paramref name="intent" /> itself, not by falling back to <c>A2B0</c>.</summary>
    internal bool HasTableOf(IccRenderingIntent intent) => Tags(Data).ContainsKey(IntentTags[(int)intent]);

    /// <summary>
    ///     The media white, as LittleCMS reads it: the <c>wtpt</c> tag, but D50 when the profile has none and when it is a
    ///     version 2 display profile, whose <c>wtpt</c> held the display's white rather than the medium's.
    /// </summary>
    internal (double X, double Y, double Z) MediaWhite()
    {
        var d50 = (0.9642, 1.0, 0.8249);
        if (MajorVersion < 4 && DeviceClass == "mntr")
            return d50;
        if (!Tags(Data).TryGetValue("wtpt", out var tag))
            return d50;
        Span<float> white = stackalloc float[3];
        Xyz(Data, tag, white);
        return (white[0], white[1], white[2]);
    }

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
        var connectionSpace = Signature(data[20..]);
        var deviceToPcs = colorSpace is "RGB " or "CMYK" && (tags.TryGetValue("A2B1", out var lut) || tags.TryGetValue("A2B0", out lut))
            ? IccLutReader.Read(data.Slice(lut.Offset, lut.Size), connectionSpace == "Lab ")
            : null;

        return new IccProfile(data.ToArray(), data[8], Signature(data[12..]), colorSpace, connectionSpace, matrixShaper, grayTrc, deviceToPcs);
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

    private static IccCurve Curve(ReadOnlySpan<byte> data, (int Offset, int Size) tag) =>
        IccCurveReader.Read(data.Slice(tag.Offset, tag.Size), out _);

    private static float S15Fixed16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32BigEndian(bytes) / 65536f;

    private static string Signature(ReadOnlySpan<byte> bytes) => System.Text.Encoding.ASCII.GetString(bytes[..4]);
}
