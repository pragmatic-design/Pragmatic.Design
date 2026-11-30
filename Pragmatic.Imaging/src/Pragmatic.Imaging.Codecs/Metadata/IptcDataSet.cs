using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     One IPTC-IIM dataset: its record (1, the envelope; 2, the application record most fields live in), its number in that
///     record, and its value as stored.
/// </summary>
public sealed class IptcDataSet
{
    private readonly byte[] _value;
    private readonly Encoding _encoding;

    internal IptcDataSet(byte record, byte number, byte[] value, Encoding encoding)
    {
        Record = record;
        Number = number;
        _value = value;
        _encoding = encoding;
    }

    /// <summary>The record: 1 for the envelope, 2 for the application record.</summary>
    public byte Record { get; }

    /// <summary>The dataset's number in its record: 2:25 is a keyword, 2:120 the caption.</summary>
    public byte Number { get; }

    /// <summary>The value as stored.</summary>
    public ReadOnlySpan<byte> Value => _value;

    /// <summary>
    ///     Whether IIM defines the value as binary rather than text: the record versions, the file format and version, the
    ///     ARM identifier and version, and the object preview's format, version and data.
    /// </summary>
    public bool IsBinary => (Record, Number) is (1, 0) or (1, 20) or (1, 22) or (1, 120) or (1, 122) or (2, 0) or (2, 200) or (2, 201) or (2, 202);

    /// <summary>
    ///     The value as text, in the block's character set: UTF-8 when the envelope declares it (1:90), else Windows-1252,
    ///     as ExifTool reads it. Invalid bytes become the replacement character. Null for a binary dataset.
    /// </summary>
    public string? Text => IsBinary ? null : _encoding.GetString(_value);

    /// <summary>A binary value of one, two or four bytes as the big-endian number it holds; null otherwise.</summary>
    public uint? Integer => !IsBinary ? null : _value.Length switch
    {
        1 => _value[0],
        2 => BinaryPrimitives.ReadUInt16BigEndian(_value),
        4 => BinaryPrimitives.ReadUInt32BigEndian(_value),
        _ => null,
    };
}
