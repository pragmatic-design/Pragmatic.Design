using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

internal class PdfDictionary : PdfObject
{
    private readonly List<KeyValuePair<PdfName, PdfObject>> _entries = [];

    public int Count => _entries.Count;

    /// <summary>The entries in the order they were set.</summary>
    public IReadOnlyList<KeyValuePair<PdfName, PdfObject>> Entries => _entries;

    public bool Remove(string key)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Key.Value, key, StringComparison.Ordinal))
            {
                _entries.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public PdfObject? this[string key]
    {
        get
        {
            foreach (var (name, value) in _entries)
            {
                if (string.Equals(name.Value, key, StringComparison.Ordinal))
                    return value;
            }

            return null;
        }
    }

    /// <summary>Sets a key, replacing an earlier value for it. Keys keep the order they were first set in, so the output is stable.</summary>
    public PdfDictionary Set(string key, PdfObject value)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Key.Value, key, StringComparison.Ordinal))
            {
                _entries[i] = new KeyValuePair<PdfName, PdfObject>(_entries[i].Key, value);
                return this;
            }
        }

        _entries.Add(new KeyValuePair<PdfName, PdfObject>(new PdfName(key), value));
        return this;
    }

    public PdfDictionary Set(string key, string name) => Set(key, new PdfName(name));

    public PdfDictionary Set(string key, int number) => Set(key, PdfNumber.Of(number));

    public PdfDictionary Set(string key, double number) => Set(key, PdfNumber.Of(number));

    public PdfDictionary Set(string key, PdfReference reference) => Set(key, new PdfIndirect(reference));

    public PdfDictionary SetText(string key, string text) => Set(key, PdfString.FromText(text));

    public override void WriteTo(IBufferWriter<byte> output) => WriteTo(output, null);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString)
    {
        output.Write("<<"u8);
        foreach (var (name, value) in _entries)
        {
            name.WriteTo(output);
            output.Write(" "u8);
            value.WriteTo(output, encryptString);
        }

        output.Write(">>"u8);
    }
}
