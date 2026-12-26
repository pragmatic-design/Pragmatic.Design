using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>
///     A dictionary, its entries in an array of their own and not in a list: a read file holds thousands, and the list
///     was one more object for each.
/// </summary>
internal class PdfDictionary : PdfObject
{
    private KeyValuePair<PdfName, PdfObject>[] _entries;
    private int _count;

    public PdfDictionary() => _entries = [];

    /// <summary>An empty dictionary with room for <paramref name="capacity" /> entries, for a copier that knows how many it will add.</summary>
    internal PdfDictionary(int capacity) => _entries = capacity == 0 ? [] : new KeyValuePair<PdfName, PdfObject>[capacity];

    /// <summary>Takes over another dictionary's entries, for a stream built from the dictionary before it, which nothing uses after.</summary>
    protected PdfDictionary(PdfDictionary adopted)
    {
        _entries = adopted._entries;
        _count = adopted._count;
    }

    public int Count => _count;

    /// <summary>The entries in the order they were set. Valid until the dictionary changes.</summary>
    public ReadOnlySpan<KeyValuePair<PdfName, PdfObject>> Entries => _entries.AsSpan(0, _count);

    public bool Remove(string key)
    {
        var index = IndexOf(key);
        if (index < 0)
            return false;
        Array.Copy(_entries, index + 1, _entries, index, _count - index - 1);
        _entries[--_count] = default;
        return true;
    }

    public PdfObject? this[string key] => IndexOf(key) is var index and >= 0 ? _entries[index].Value : null;

    /// <summary>Sets a key, replacing an earlier value for it. Keys keep the order they were first set in, so the output is stable.</summary>
    public PdfDictionary Set(string key, PdfObject value)
    {
        var index = IndexOf(key);
        if (index >= 0)
            _entries[index] = new KeyValuePair<PdfName, PdfObject>(_entries[index].Key, value);
        else
            Append(PdfNames.Of(key), value);
        return this;
    }

    /// <summary>Sets a key given as a name object, which the dictionary keeps: a parser or a copier passes the one it already holds.</summary>
    public PdfDictionary Set(PdfName key, PdfObject value)
    {
        var index = IndexOf(key.Value);
        if (index >= 0)
            _entries[index] = new KeyValuePair<PdfName, PdfObject>(_entries[index].Key, value);
        else
            Append(key, value);
        return this;
    }

    /// <summary>Adds an entry without looking for an earlier one: for a copy of a dictionary whose keys are distinct already.</summary>
    internal void Append(PdfName key, PdfObject value)
    {
        if (_count == _entries.Length)
            Array.Resize(ref _entries, Math.Max(4, _entries.Length * 2));
        _entries[_count++] = new KeyValuePair<PdfName, PdfObject>(key, value);
    }

    public PdfDictionary Set(string key, string name) => Set(key, PdfNames.Of(name));

    public PdfDictionary Set(string key, int number) => Set(key, PdfNumber.Of(number));

    public PdfDictionary Set(string key, double number) => Set(key, PdfNumber.Of(number));

    public PdfDictionary Set(string key, PdfReference reference) => Set(key, new PdfIndirect(reference));

    public PdfDictionary SetText(string key, string text) => Set(key, PdfString.FromText(text));

    public override void WriteTo(IBufferWriter<byte> output) => WriteTo(output, null);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString)
    {
        output.Write("<<"u8);
        foreach (var (name, value) in Entries)
        {
            name.WriteTo(output);
            output.Write(" "u8);
            value.WriteTo(output, encryptString);
        }

        output.Write(">>"u8);
    }

    private int IndexOf(string key)
    {
        for (var i = 0; i < _count; i++)
        {
            if (string.Equals(_entries[i].Key.Value, key, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }
}
