using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     One tag of an EXIF block, as stored: its directory, number, type, count and value bytes in the block's byte order.
///     <see cref="Text" /> and <see cref="Numbers" /> read the value; a tag no typed property covers is reached this way.
/// </summary>
public sealed class ExifEntry
{
    private readonly byte[] _value;
    private readonly bool _bigEndian;

    internal ExifEntry(ExifIfd ifd, ushort tag, ExifType type, uint count, byte[] value, bool bigEndian, int valueOffset = -1)
    {
        Ifd = ifd;
        Tag = tag;
        Type = type;
        Count = count;
        _value = value;
        _bigEndian = bigEndian;
        ValueOffset = valueOffset;
    }

    // Where the value lay in the block it was read from, or -1 when it was inline or written by an editor: the writer
    // keeps a maker note there, since makers address its inside from the block's start.
    internal int ValueOffset { get; }

    public ExifIfd Ifd { get; }

    public ushort Tag { get; }

    public ExifType Type { get; }

    /// <summary>The number of values (of characters, for ASCII; of bytes, for Undefined).</summary>
    public uint Count { get; }

    /// <summary>The value's bytes as the block stores them, in its byte order.</summary>
    public ReadOnlySpan<byte> Value => _value;

    /// <summary>Whether the block, and so <see cref="Value" />, is big-endian (Motorola).</summary>
    public bool BigEndian => _bigEndian;

    /// <summary>An ASCII value as text, up to its first NUL; null for another type.</summary>
    public string? Text
    {
        get
        {
            if (Type != ExifType.Ascii)
                return null;
            var end = Array.IndexOf(_value, (byte)0);
            return Encoding.UTF8.GetString(_value, 0, end < 0 ? _value.Length : end);
        }
    }

    /// <summary>
    ///     A numeric value's numbers: integers as they are, a rational as numerator over denominator (NaN for a zero
    ///     denominator), floats widened. Empty for ASCII and Undefined, whose bytes are in <see cref="Value" />.
    /// </summary>
    public double[] Numbers
    {
        get
        {
            var size = SizeOf(Type);
            if (size == 0 || Type is ExifType.Ascii or ExifType.Undefined)
                return [];
            var count = _value.Length / size;
            var numbers = new double[count];
            for (var i = 0; i < count; i++)
                numbers[i] = Number(_value.AsSpan(i * size, size));
            return numbers;
        }
    }

    /// <summary>The first number of a numeric value, or null when it has none.</summary>
    public double? First => Numbers is [var first, ..] ? first : null;

    /// <summary>The bytes one value of <paramref name="type" /> takes, or 0 for a type TIFF does not define.</summary>
    public static int SizeOf(ExifType type) => type switch
    {
        ExifType.Byte or ExifType.Ascii or ExifType.SByte or ExifType.Undefined => 1,
        ExifType.Short or ExifType.SShort => 2,
        ExifType.Long or ExifType.SLong or ExifType.Float => 4,
        ExifType.Rational or ExifType.SRational or ExifType.Double => 8,
        _ => 0,
    };

    private double Number(ReadOnlySpan<byte> bytes) => Type switch
    {
        ExifType.Byte => bytes[0],
        ExifType.SByte => (sbyte)bytes[0],
        ExifType.Short => U16(bytes),
        ExifType.SShort => (short)U16(bytes),
        ExifType.Long => U32(bytes),
        ExifType.SLong => (int)U32(bytes),
        ExifType.Rational => Ratio(U32(bytes), U32(bytes[4..])),
        ExifType.SRational => Ratio((int)U32(bytes), (int)U32(bytes[4..])),
        ExifType.Float => BitConverter.Int32BitsToSingle((int)U32(bytes)),
        _ => BitConverter.Int64BitsToDouble((long)U64(bytes)),
    };

    private static double Ratio(double numerator, double denominator) => denominator == 0 ? double.NaN : numerator / denominator;

    private ushort U16(ReadOnlySpan<byte> b) => _bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(b) : BinaryPrimitives.ReadUInt16LittleEndian(b);

    private uint U32(ReadOnlySpan<byte> b) => _bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(b) : BinaryPrimitives.ReadUInt32LittleEndian(b);

    private ulong U64(ReadOnlySpan<byte> b) => _bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(b) : BinaryPrimitives.ReadUInt64LittleEndian(b);
}
