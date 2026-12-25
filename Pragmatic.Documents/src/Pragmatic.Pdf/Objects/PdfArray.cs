using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>An array, its items in an array of their own and not in a list: one object fewer for each of the thousands a file holds.</summary>
internal sealed class PdfArray : PdfObject
{
    private PdfObject[] _items;
    private int _count;

    public PdfArray() => _items = [];

    public PdfArray(int capacity) => _items = capacity == 0 ? [] : new PdfObject[capacity];

    public PdfArray(params PdfObject[] items)
    {
        _items = [.. items];
        _count = items.Length;
    }

    public int Count => _count;

    public PdfObject this[int index]
    {
        get => (uint)index < (uint)_count ? _items[index] : throw new ArgumentOutOfRangeException(nameof(index));
        set => _items[(uint)index < (uint)_count ? index : throw new ArgumentOutOfRangeException(nameof(index))] = value;
    }

    public PdfArray Add(PdfObject item)
    {
        if (_count == _items.Length)
            Array.Resize(ref _items, Math.Max(4, _items.Length * 2));
        _items[_count++] = item;
        return this;
    }

    public void RemoveAt(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));
        Array.Copy(_items, index + 1, _items, index, _count - index - 1);
        _items[--_count] = null!;
    }

    public PdfArray Add(double number) => Add(PdfNumber.Of(number));

    public PdfArray Add(int number) => Add(PdfNumber.Of(number));

    public PdfArray Add(PdfReference reference) => Add(new PdfIndirect(reference));

    public static PdfArray OfNumbers(params ReadOnlySpan<double> numbers)
    {
        var array = new PdfArray(numbers.Length);
        foreach (var n in numbers)
            array.Add(n);
        return array;
    }

    public override void WriteTo(IBufferWriter<byte> output) => WriteTo(output, null);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString)
    {
        output.Write("["u8);
        for (var i = 0; i < _count; i++)
        {
            if (i > 0)
                output.Write(" "u8);
            _items[i].WriteTo(output, encryptString);
        }

        output.Write("]"u8);
    }
}
