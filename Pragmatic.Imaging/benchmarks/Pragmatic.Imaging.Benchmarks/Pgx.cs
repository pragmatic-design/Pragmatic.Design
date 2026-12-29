using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     One component of a PGX file, the format of the JPEG 2000 conformance references (ITU-T T.803): a header
///     <c>PG ML|LM [+|-] depth width height</c>, one whitespace character, then the samples, big-endian after <c>ML</c> and
///     little-endian after <c>LM</c>, in one byte up to 8 bits, two up to 16 and four above.
/// </summary>
internal sealed class Pgx(int width, int height, int[] samples)
{
    public int Width => width;
    public int Height => height;
    public ReadOnlySpan<int> Samples => samples;

    public static Pgx Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var position = 0;
        if (Word(data, ref position) != "PG")
            throw new InvalidDataException($"{path}: not a PGX file.");
        var order = Word(data, ref position);
        var bigEndian = order switch
        {
            "ML" => true,
            "LM" => false,
            _ => throw new InvalidDataException($"{path}: the byte order {order} is neither ML nor LM."),
        };
        SkipBlanks(data, ref position);
        // OpenJPEG writes the sign apart from the depth or against it ("+ 8", "-12"): both read the same.
        var signed = data[position] == (byte)'-';
        if (data[position] is (byte)'+' or (byte)'-')
            position++;
        var depth = Number(data, ref position, path);
        var width = Number(data, ref position, path);
        var height = Number(data, ref position, path);
        position++;
        var size = depth <= 8 ? 1 : depth <= 16 ? 2 : 4;
        if (data.Length - position < (long)width * height * size)
            throw new InvalidDataException($"{path}: {width} x {height} samples of {depth} bits do not fit in the file.");
        var samples = new int[width * height];
        for (var i = 0; i < samples.Length; i++, position += size)
            samples[i] = Sample(data.AsSpan(position, size), bigEndian, signed);
        return new Pgx(width, height, samples);
    }

    private static int Sample(ReadOnlySpan<byte> bytes, bool bigEndian, bool signed) => bytes.Length switch
    {
        1 => signed ? (sbyte)bytes[0] : bytes[0],
        2 when signed => bigEndian ? BinaryPrimitives.ReadInt16BigEndian(bytes) : BinaryPrimitives.ReadInt16LittleEndian(bytes),
        2 => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes),
        _ => bigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes),
    };

    private static string Word(byte[] data, ref int position)
    {
        SkipBlanks(data, ref position);
        var start = position;
        while (position < data.Length && char.IsAsciiLetter((char)data[position]))
            position++;
        return Encoding.ASCII.GetString(data, start, position - start);
    }

    private static int Number(byte[] data, ref int position, string path)
    {
        SkipBlanks(data, ref position);
        var start = position;
        while (position < data.Length && char.IsAsciiDigit((char)data[position]))
            position++;
        if (position == start)
            throw new InvalidDataException($"{path}: a number is missing from the header.");
        return int.Parse(Encoding.ASCII.GetString(data, start, position - start), CultureInfo.InvariantCulture);
    }

    private static void SkipBlanks(byte[] data, ref int position)
    {
        while (position < data.Length && data[position] is (byte)' ' or (byte)'\t')
            position++;
    }
}
