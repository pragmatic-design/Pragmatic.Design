using System.Globalization;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     An IPTC-IIM block: every dataset as stored, and the application record's common fields typed. A field IIM lets repeat,
///     as keywords and by-lines do, gives every value.
/// </summary>
public sealed class IptcData
{
    private readonly byte[] _block;

    internal IptcData(byte[] block, bool utf8, IReadOnlyList<IptcDataSet> dataSets, bool damaged)
    {
        _block = block;
        IsUtf8 = utf8;
        DataSets = dataSets;
        IsDamaged = damaged;
    }

    /// <summary>
    ///     Whether reading stopped before the end of the block, on a dataset running past it or a byte that starts none:
    ///     <see cref="DataSets" /> holds what came before. Zeros after the last dataset are padding, not damage.
    /// </summary>
    public bool IsDamaged { get; }

    /// <summary>The block as stored: the datasets, without the Photoshop resource or the PNG text around them.</summary>
    public ReadOnlySpan<byte> Block => _block;

    /// <summary>Whether the envelope declares UTF-8 (1:90); without it, text is read as Windows-1252.</summary>
    public bool IsUtf8 { get; }

    /// <summary>Every dataset, in the order stored.</summary>
    public IReadOnlyList<IptcDataSet> DataSets { get; }

    /// <summary>The first dataset with this record and number, or null.</summary>
    public IptcDataSet? Find(byte record, byte number) => DataSets.FirstOrDefault(d => d.Record == record && d.Number == number);

    /// <summary>The text of every dataset with this record and number, in order.</summary>
    public IReadOnlyList<string> Texts(byte record, byte number) =>
        [.. DataSets.Where(d => d.Record == record && d.Number == number && d.Text is not null).Select(d => d.Text!)];

    /// <summary>2:5, the object name: a title.</summary>
    public string? ObjectName => Text(5);

    /// <summary>2:120, the caption or abstract.</summary>
    public string? Caption => Text(120);

    /// <summary>2:105, the headline.</summary>
    public string? Headline => Text(105);

    /// <summary>2:80, every by-line: the creators.</summary>
    public IReadOnlyList<string> Creators => Texts(2, 80);

    /// <summary>2:25, every keyword.</summary>
    public IReadOnlyList<string> Keywords => Texts(2, 25);

    /// <summary>2:116, the copyright notice.</summary>
    public string? Copyright => Text(116);

    /// <summary>2:110, the credit line.</summary>
    public string? Credit => Text(110);

    /// <summary>2:115, the source.</summary>
    public string? Source => Text(115);

    /// <summary>2:90, the city.</summary>
    public string? City => Text(90);

    /// <summary>2:92, the sub-location.</summary>
    public string? SubLocation => Text(92);

    /// <summary>2:95, the province or state.</summary>
    public string? State => Text(95);

    /// <summary>2:100, the country's ISO 3166 code.</summary>
    public string? CountryCode => Text(100);

    /// <summary>2:101, the country's name.</summary>
    public string? Country => Text(101);

    /// <summary>2:40, the special instructions.</summary>
    public string? SpecialInstructions => Text(40);

    /// <summary>2:55, the date the content was created (CCYYMMDD); null when absent or not a date.</summary>
    public DateOnly? DateCreated =>
        DateOnly.TryParseExact(Text(55), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>2:60, the time the content was created (HHMMSS±HHMM), as written.</summary>
    public string? TimeCreated => Text(60);

    private string? Text(byte number) => Find(2, number)?.Text;
}
