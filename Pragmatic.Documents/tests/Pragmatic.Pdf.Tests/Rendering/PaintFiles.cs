using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>The objects the shading, pattern and colour space tests write: functions, shadings, mesh data and resources.</summary>
internal static class PaintFiles
{
    public static PdfArray Numbers(params double[] numbers) => PdfArray.OfNumbers(numbers);

    public static PdfArray Booleans(params bool[] values)
    {
        var array = new PdfArray();
        foreach (var value in values)
            array.Add(PdfBoolean.Of(value));
        return array;
    }

    public static PdfArray Names(params string[] names)
    {
        var array = new PdfArray();
        foreach (var name in names)
            array.Add(PdfNames.Of(name));
        return array;
    }

    /// <summary>A type 2 function from <paramref name="c0" /> to <paramref name="c1" /> over 0 to 1.</summary>
    public static PdfDictionary Exponential(double[] c0, double[] c1, double n = 1) =>
        new PdfDictionary().Set("FunctionType", 2).Set("Domain", Numbers(0, 1)).Set("C0", Numbers(c0)).Set("C1", Numbers(c1)).Set("N", n);

    /// <summary>A type 4 function: <paramref name="program" /> over the domain and range given.</summary>
    public static PdfReference PostScript(PdfFileWriter file, string program, double[] domain, double[] range) =>
        file.WriteStream(new PdfDictionary().Set("FunctionType", 4).Set("Domain", Numbers(domain)).Set("Range", Numbers(range)), Encoding.ASCII.GetBytes(program));

    /// <summary>Resources holding one entry of a category: a shading, a pattern, a colour space.</summary>
    public static PdfDictionary Resource(string category, string name, PdfObject value) =>
        new PdfDictionary().Set(category, new PdfDictionary().Set(name, value));

    /// <summary>The bytes of mesh data: each value written big-endian in the bytes given.</summary>
    public static byte[] Mesh(params (long Value, int Bytes)[] fields)
    {
        var bytes = new List<byte>();
        foreach (var (value, count) in fields)
            for (var b = count - 1; b >= 0; b--)
                bytes.Add((byte)(value >> (8 * b)));
        return [.. bytes];
    }
}
