using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Reads an <c>A2B</c> tag of three inputs (RGB) or four (CMYK) and three outputs: a <c>lut8Type</c> (<c>mft1</c>), a
///     <c>lut16Type</c> (<c>mft2</c>) or a <c>lutAtoBType</c> (<c>mAB </c>), as ICC.1 lays them out; and a <c>B2A</c> tag,
///     the other way, from the connection space to the device (<see cref="ReadPcsToDevice" />).
/// </summary>
internal static class IccLutReader
{
    /// <param name="bytes">The tag's bytes.</param>
    /// <param name="labConnection">Whether the profile's connection space is Lab; XYZ otherwise.</param>
    /// <exception cref="ImageDecodeException">Not one of the three types, not three or four in and three out, or cut short.</exception>
    public static IccLut Read(ReadOnlySpan<byte> bytes, bool labConnection)
    {
        if (bytes.Length < 12)
            throw new ImageDecodeException("An ICC lookup table tag is shorter than its header.");
        int inputs = bytes[8];
        if (inputs is not (3 or 4) || bytes[9] != 3)
            throw new ImageDecodeException($"An ICC lookup table of {bytes[8]} inputs and {bytes[9]} outputs is not one of three or four and three.");
        if (bytes.StartsWith("mft2"u8))
            return Lut16(bytes, inputs, labConnection ? IccLutEncoding.LabLegacy16 : IccLutEncoding.Xyz);
        if (bytes.StartsWith("mft1"u8))
            return Lut8(bytes, inputs, labConnection ? IccLutEncoding.Lab : IccLutEncoding.Xyz);
        if (bytes.StartsWith("mAB "u8))
            return LutAtoB(bytes, inputs, labConnection ? IccLutEncoding.Lab : IccLutEncoding.Xyz);
        throw new ImageDecodeException($"An ICC lookup table of type '{System.Text.Encoding.ASCII.GetString(bytes[..4])}' is not mft1, mft2 or mAB.");
    }

    /// <summary>
    ///     Reads a <c>B2A</c> tag of three inputs (the connection space) and <paramref name="channels" /> outputs: a
    ///     <c>lut8Type</c>, a <c>lut16Type</c> or a <c>lutBtoAType</c> (<c>mBA </c>), with the stages LittleCMS builds from
    ///     each (<c>Type_LUT8_Read</c>, <c>Type_LUT16_Read</c>, <c>Type_LUTB2A_Read</c>).
    /// </summary>
    /// <param name="bytes">The tag's bytes.</param>
    /// <param name="labConnection">Whether the profile's connection space is Lab; XYZ otherwise.</param>
    /// <param name="channels">The device's channels, which the table must give.</param>
    /// <exception cref="ImageDecodeException">Not one of the three types, not three in and that many out, or cut short.</exception>
    public static IccPcsToDevice ReadPcsToDevice(ReadOnlySpan<byte> bytes, bool labConnection, int channels)
    {
        if (bytes.Length < 12)
            throw new ImageDecodeException("An ICC lookup table tag is shorter than its header.");
        if (bytes[8] != 3 || bytes[9] != channels)
            throw new ImageDecodeException($"An ICC B2A table of {bytes[8]} inputs and {bytes[9]} outputs is not one of three and {channels}.");
        // LittleCMS reads a lookup table of a Lab connection space trilinearly as output (ChangeInterpolationToTrilinear).
        if (bytes.StartsWith("mft2"u8))
            return LegacyPcsToDevice(bytes, channels, labConnection ? IccLutEncoding.LabLegacy16 : IccLutEncoding.Xyz, labConnection, 2);
        if (bytes.StartsWith("mft1"u8))
            return LegacyPcsToDevice(bytes, channels, labConnection ? IccLutEncoding.Lab : IccLutEncoding.Xyz, labConnection, 1);
        if (bytes.StartsWith("mBA "u8))
            return LutBtoA(bytes, channels, labConnection ? IccLutEncoding.Lab : IccLutEncoding.Xyz, labConnection);
        throw new ImageDecodeException($"An ICC B2A table of type '{System.Text.Encoding.ASCII.GetString(bytes[..4])}' is not mft1, mft2 or mBA.");
    }

    // lut8Type and lut16Type of three inputs: the matrix, applied when it is not the identity as LittleCMS applies it to any
    // three-input table, then input curves, the table and output curves, as Lut16 and Lut8 below lay them out.
    private static IccPcsToDevice LegacyPcsToDevice(ReadOnlySpan<byte> bytes, int channels, IccLutEncoding encoding, bool trilinear, int size)
    {
        if (bytes.Length < 52)
            throw new ImageDecodeException("An ICC lut8Type or lut16Type is shorter than its header.");
        var matrix = new float[12];
        var identity = true;
        for (var i = 0; i < 9; i++)
        {
            matrix[i] = BinaryPrimitives.ReadInt32BigEndian(bytes[(12 + i * 4)..]) / 65536f;
            identity &= matrix[i] == (i % 4 == 0 ? 1f : 0f);
        }

        int points = bytes[10];
        int inputEntries = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(bytes[48..]) : 256;
        int outputEntries = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(bytes[50..]) : 256;
        if (inputEntries < 2 || outputEntries < 2)
            throw new ImageDecodeException("An ICC lut16Type curve has fewer than two entries.");
        var tableValues = GridValues(points, 3) / 3 * channels;
        var at = size == 2 ? 52 : 48;
        if (bytes.Length < at + (3L * inputEntries + tableValues + (long)channels * outputEntries) * size)
            throw new ImageDecodeException("An ICC lut8Type or lut16Type is shorter than its curves and table.");

        var input = Curves(bytes, ref at, 3, inputEntries, size);
        var table = new IccLutTable(Grid(points, 3), Samples(bytes, ref at, (int)tableValues, size), channels);
        var output = Curves(bytes, ref at, channels, outputEntries, size);
        return new IccPcsToDevice(null, identity ? null : matrix, input, table, output, encoding, trilinear);
    }

    // lutBtoAType: the offsets of lutAtoBType, the stages in the other order, B curves first, A curves last. A stage whose
    // offset is zero is absent, as LittleCMS skips it; with other than three outputs the table must be there, being what
    // takes three to them.
    private static IccPcsToDevice LutBtoA(ReadOnlySpan<byte> bytes, int channels, IccLutEncoding encoding, bool trilinear)
    {
        if (bytes.Length < 32)
            throw new ImageDecodeException("An ICC lutBtoAType is shorter than its header.");
        var offsetB = Offset(bytes, 12);
        var offsetMatrix = Offset(bytes, 16);
        var offsetM = Offset(bytes, 20);
        var offsetClut = Offset(bytes, 24);
        var offsetA = Offset(bytes, 28);
        if (channels != 3 && offsetClut == 0)
            throw new ImageDecodeException($"An ICC lutBtoAType of {channels} outputs has no table to take three to them.");

        var b = offsetB == 0 ? null : CurveSet(bytes, offsetB, 3);
        var matrix = offsetMatrix == 0 ? null : Matrix(bytes, offsetMatrix);
        var m = offsetM == 0 ? null : CurveSet(bytes, offsetM, 3);
        var table = offsetClut == 0 ? null : Clut(bytes, offsetClut, 3, channels);
        var a = offsetA == 0 ? Enumerable.Repeat(IccCurve.Identity, channels).ToArray() : CurveSet(bytes, offsetA, channels);
        return new IccPcsToDevice(b, matrix, m, table, a, encoding, trilinear);
    }

    // lut16Type: the header, a 3 x 3 matrix (for XYZ input only), the entries of each input and output curve, then the
    // input curves, the table and the output curves, all u16.
    private static IccLut Lut16(ReadOnlySpan<byte> bytes, int inputs, IccLutEncoding encoding)
    {
        if (bytes.Length < 52)
            throw new ImageDecodeException("An ICC lut16Type is shorter than its header.");
        int points = bytes[10];
        int inputEntries = BinaryPrimitives.ReadUInt16BigEndian(bytes[48..]);
        int outputEntries = BinaryPrimitives.ReadUInt16BigEndian(bytes[50..]);
        if (inputEntries < 2 || outputEntries < 2)
            throw new ImageDecodeException("An ICC lut16Type curve has fewer than two entries.");
        var tableValues = GridValues(points, inputs);
        if (bytes.Length < 52 + (inputs * inputEntries + tableValues + 3L * outputEntries) * 2)
            throw new ImageDecodeException("An ICC lut16Type is shorter than its curves and table.");

        var at = 52;
        var input = Curves(bytes, ref at, inputs, inputEntries, 2);
        var table = new IccLutTable(Grid(points, inputs), Samples(bytes, ref at, (int)tableValues, 2));
        var output = Curves(bytes, ref at, 3, outputEntries, 2);
        return new IccLut(inputs, input, table, null, null, output, encoding);
    }

    // lut8Type: the header and matrix as lut16Type, then 256-entry input curves, the table and 256-entry output curves, all u8.
    private static IccLut Lut8(ReadOnlySpan<byte> bytes, int inputs, IccLutEncoding encoding)
    {
        int points = bytes[10];
        var tableValues = GridValues(points, inputs);
        if (bytes.Length < 48 + inputs * 256L + tableValues + 3 * 256L)
            throw new ImageDecodeException("An ICC lut8Type is shorter than its curves and table.");

        var at = 48;
        var input = Curves(bytes, ref at, inputs, 256, 1);
        var table = new IccLutTable(Grid(points, inputs), Samples(bytes, ref at, (int)tableValues, 1));
        var output = Curves(bytes, ref at, 3, 256, 1);
        return new IccLut(inputs, input, table, null, null, output, encoding);
    }

    // lutAtoBType: offsets, from the tag's start, to the B curves, the matrix, the M curves, the table and the A curves;
    // zero for a stage that is absent. The B curves are always there; with four inputs the table is too, being what takes
    // them to three.
    private static IccLut LutAtoB(ReadOnlySpan<byte> bytes, int inputs, IccLutEncoding encoding)
    {
        if (bytes.Length < 32)
            throw new ImageDecodeException("An ICC lutAtoBType is shorter than its header.");
        var offsetB = Offset(bytes, 12);
        var offsetMatrix = Offset(bytes, 16);
        var offsetM = Offset(bytes, 20);
        var offsetClut = Offset(bytes, 24);
        var offsetA = Offset(bytes, 28);
        if (offsetB == 0)
            throw new ImageDecodeException("An ICC lutAtoBType has no B curves.");
        if (inputs != 3 && offsetClut == 0)
            throw new ImageDecodeException($"An ICC lutAtoBType of {inputs} inputs has no table to take them to three.");

        var b = CurveSet(bytes, offsetB, 3);
        var m = offsetM == 0 ? null : CurveSet(bytes, offsetM, 3);
        var a = offsetA == 0 ? null : CurveSet(bytes, offsetA, inputs);
        var matrix = offsetMatrix == 0 ? null : Matrix(bytes, offsetMatrix);
        var table = offsetClut == 0 ? null : Clut(bytes, offsetClut, inputs, 3);
        return new IccLut(inputs, a, table, m, matrix, b, encoding);
    }

    private static long GridValues(int points, int inputs)
    {
        var values = 3L;
        for (var i = 0; i < inputs; i++)
            values *= points;
        return values;
    }

    private static int[] Grid(int points, int inputs)
    {
        var grid = new int[inputs];
        Array.Fill(grid, points);
        return grid;
    }

    private static int Offset(ReadOnlySpan<byte> bytes, int at)
    {
        var offset = BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
        if (offset >= bytes.Length)
            throw new ImageDecodeException($"An ICC lutAtoBType points past its end ({offset} of {bytes.Length}).");
        return (int)offset;
    }

    // `count` curves one after the other, each padded to four bytes.
    private static IccCurve[] CurveSet(ReadOnlySpan<byte> bytes, int at, int count)
    {
        var curves = new IccCurve[count];
        for (var i = 0; i < count; i++)
        {
            if (at >= bytes.Length)
                throw new ImageDecodeException("An ICC lutAtoBType's curves run past its end.");
            curves[i] = IccCurveReader.Read(bytes[at..], out var length);
            at += (length + 3) & ~3;
        }

        return curves;
    }

    // Nine s15Fixed16 numbers of a 3 x 3 matrix, row by row, and three offsets.
    private static float[] Matrix(ReadOnlySpan<byte> bytes, int at)
    {
        if (bytes.Length < at + 48)
            throw new ImageDecodeException("An ICC lutAtoBType's matrix runs past its end.");
        var matrix = new float[12];
        for (var i = 0; i < 12; i++)
            matrix[i] = BinaryPrimitives.ReadInt32BigEndian(bytes[(at + i * 4)..]) / 65536f;
        return matrix;
    }

    // The grid points of each of the 16 possible inputs (`inputs` used), the precision in bytes, three pad bytes, the values,
    // `outputs` for every point.
    private static IccLutTable Clut(ReadOnlySpan<byte> bytes, int at, int inputs, int outputs)
    {
        if (bytes.Length < at + 20)
            throw new ImageDecodeException("An ICC lutAtoBType's table runs past its end.");
        var points = new int[inputs];
        for (var i = 0; i < inputs; i++)
            points[i] = bytes[at + i];
        int precision = bytes[at + 16];
        if (precision is not (1 or 2))
            throw new ImageDecodeException($"An ICC lutAtoBType's table has a precision of {precision} bytes; ICC defines 1 and 2.");
        long count = outputs;
        foreach (var p in points)
            count *= p;
        if (bytes.Length < at + 20 + count * precision)
            throw new ImageDecodeException("An ICC lutAtoBType's table is shorter than its grid.");
        var position = at + 20;
        return new IccLutTable(points, Samples(bytes, ref position, (int)count, precision), outputs);
    }

    // `count` sampled curves of `entries` each.
    private static IccCurve[] Curves(ReadOnlySpan<byte> bytes, ref int at, int count, int entries, int size)
    {
        var curves = new IccCurve[count];
        for (var c = 0; c < count; c++)
            curves[c] = IccCurve.Table(Samples(bytes, ref at, entries, size));
        return curves;
    }

    // `count` unsigned numbers of `size` bytes from `at`, as 0 to 1.
    private static float[] Samples(ReadOnlySpan<byte> bytes, ref int at, int count, int size)
    {
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + i * 2)..]) / 65535f : bytes[at + i] / 255f;
        }

        at += count * size;
        return samples;
    }
}
