using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Sets and removes IPTC-IIM datasets of the application record (2), and writes the block: every dataset not named
///     comes out as it went in, the binary ones byte for byte.
/// </summary>
/// <remarks>
///     <para>
///         The writer owns the record versions (1:0, 2:0) and the character set (1:90). Text is written in Windows-1252
///         while every value fits it and the source did not declare UTF-8; otherwise the block declares UTF-8 and every
///         text dataset is written in it, so a value outside Windows-1252 does not turn the others into mojibake.
///     </para>
///     <para>Datasets are written in record and number order, as IIM 4.2 requires; repetitions keep their order.</para>
/// </remarks>
public sealed class IptcEditor
{
    private const ushort RecordVersion = 4;

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(
        1252, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback)!;

    private readonly List<Entry> _entries = [];
    private readonly bool _utf8;
    private readonly byte[]? _envelopeVersion;
    private readonly byte[]? _applicationVersion;

    /// <summary>An editor over a new, empty block.</summary>
    public IptcEditor()
    {
    }

    /// <summary>An editor over <paramref name="source" />'s datasets.</summary>
    public IptcEditor(IptcData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _utf8 = source.IsUtf8;
        _envelopeVersion = source.Find(1, 0)?.Value.ToArray();
        _applicationVersion = source.Find(2, 0)?.Value.ToArray();
        foreach (var dataSet in source.DataSets)
        {
            if (Owned(dataSet.Record, dataSet.Number))
                continue;
            _entries.Add(dataSet.IsBinary
                ? new Entry(dataSet.Record, dataSet.Number, null, dataSet.Value.ToArray())
                : new Entry(dataSet.Record, dataSet.Number, dataSet.Text, null));
        }
    }

    /// <summary>Sets an application-record dataset to one text, replacing every occurrence: 2:120 the caption, 2:5 the object name.</summary>
    /// <exception cref="ArgumentException">The dataset is binary or the writer's own (2:0).</exception>
    public IptcEditor SetText(byte number, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SetTexts(number, [text]);
    }

    /// <summary>Sets a repeatable application-record dataset to these texts, in order: 2:25 keywords, 2:80 by-lines.</summary>
    /// <exception cref="ArgumentException">The dataset is binary or the writer's own (2:0).</exception>
    public IptcEditor SetTexts(byte number, IEnumerable<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (number is 0 or 200 or 201 or 202)
            throw new ArgumentException($"2:{number} is binary or the writer's own, not text.", nameof(number));
        var values = texts.Select(t => t ?? throw new ArgumentException("A text is null.", nameof(texts))).ToList();
        Remove(2, number);
        _entries.AddRange(values.Select(t => new Entry(2, number, t, null)));
        return this;
    }

    /// <summary>Removes every dataset with this record and number; false when there was none.</summary>
    /// <exception cref="ArgumentException">The dataset is the writer's own (1:0, 1:90, 2:0).</exception>
    public bool Remove(byte record, byte number)
    {
        if (Owned(record, number))
            throw new ArgumentException($"{record}:{number} is written by the writer.", nameof(number));
        return _entries.RemoveAll(e => e.Record == record && e.Number == number) > 0;
    }

    /// <summary>The block, empty when no dataset is left.</summary>
    public byte[] ToBlock()
    {
        if (_entries.Count == 0)
            return [];
        var utf8 = _utf8 || _entries.Any(e => e.Text is not null && !FitsWindows1252(e.Text));
        var encoding = utf8 ? Encoding.UTF8 : Windows1252;

        var all = new List<(byte Record, byte Number, byte[] Value)>();
        // The record versions the source had are kept; a record written new gets version 4, IIM 4.2's.
        if (utf8 || _envelopeVersion is not null || _entries.Any(e => e.Record == 1))
            all.Add((1, 0, _envelopeVersion ?? Version()));
        if (utf8)
            all.Add((1, 90, [0x1B, 0x25, 0x47]));
        if (_applicationVersion is not null || _entries.Any(e => e.Record == 2))
            all.Add((2, 0, _applicationVersion ?? Version()));
        all.AddRange(_entries.Select(e => (e.Record, e.Number, e.Binary ?? encoding.GetBytes(e.Text!))));

        using var output = new MemoryStream();
        foreach (var (record, number, value) in all.OrderBy(d => d.Record).ThenBy(d => d.Number))
            WriteDataSet(output, record, number, value);
        return output.ToArray();
    }

    private static bool Owned(byte record, byte number) => (record, number) is (1, 0) or (1, 90) or (2, 0);

    private static byte[] Version()
    {
        var value = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(value, RecordVersion);
        return value;
    }

    private static bool FitsWindows1252(string text)
    {
        try
        {
            Windows1252.GetByteCount(text);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    // A tag marker, record, number and length; a value of 32768 bytes or more takes an extended length: 0x8004 and four
    // bytes.
    private static void WriteDataSet(Stream output, byte record, byte number, byte[] value)
    {
        Span<byte> header = stackalloc byte[9];
        header[0] = 0x1C;
        header[1] = record;
        header[2] = number;
        var length = 5;
        if (value.Length < 0x8000)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header[3..], (ushort)value.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(header[3..], 0x8004);
            BinaryPrimitives.WriteUInt32BigEndian(header[5..], (uint)value.Length);
            length = 9;
        }

        output.Write(header[..length]);
        output.Write(value);
    }

    private sealed record Entry(byte Record, byte Number, string? Text, byte[]? Binary);
}
