using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

internal sealed class PdfArray : PdfObject
{
    private readonly List<PdfObject> _items;

    public PdfArray() => _items = [];

    public PdfArray(int capacity) => _items = new List<PdfObject>(capacity);

    public PdfArray(params PdfObject[] items) => _items = [.. items];

    public int Count => _items.Count;

    public PdfObject this[int index]
    {
        get => _items[index];
        set => _items[index] = value;
    }

    public PdfArray Add(PdfObject item)
    {
        _items.Add(item);
        return this;
    }

    public void RemoveAt(int index) => _items.RemoveAt(index);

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
        for (var i = 0; i < _items.Count; i++)
        {
            if (i > 0)
                output.Write(" "u8);
            _items[i].WriteTo(output, encryptString);
        }

        output.Write("]"u8);
    }
}
