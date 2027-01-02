using System.Buffers;
using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A colour the layout paints with, as the model wrote it: RGB, process CMYK, or a spot colour written as a Separation
///     (ISO 32000-1 §8.6.6.4) whose alternate is its CMYK at full tint.
/// </summary>
internal readonly record struct Paint(DocumentColor Color)
{
    public static readonly Paint Black = new(DocumentColor.BlackRgb);

    /// <summary>The colour a style property writes, in any form <see cref="DocumentColor" /> reads.</summary>
    public static Paint Parse(string value)
        => DocumentColor.TryParse(value, out var color)
            ? new Paint(color)
            : throw new PdfRenderException($"'{value}' is not a colour: expected #RRGGBB, RRGGBB, #RGB, a highlight name, cmyk(c, m, y, k) or spot(name, tint, cmyk(c, m, y, k)).");

    public DocumentColorKind Kind => Color.Kind;

    /// <summary>Sets it as the fill colour of <paramref name="content" />.</summary>
    public void Fill(ContentStreamBuilder content)
    {
        switch (Color.Kind)
        {
            case DocumentColorKind.Cmyk:
                content.SetFillCmyk(Color.Cyan, Color.Magenta, Color.Yellow, Color.Black);
                break;
            case DocumentColorKind.Spot:
                content.SetFillColor(Register(content), [Color.Tint]);
                break;
            default:
                content.SetFillColor(Color.Red, Color.Green, Color.Blue);
                break;
        }
    }

    /// <summary>Sets it as the stroke colour of <paramref name="content" />.</summary>
    public void Stroke(ContentStreamBuilder content)
    {
        switch (Color.Kind)
        {
            case DocumentColorKind.Cmyk:
                content.SetStrokeCmyk(Color.Cyan, Color.Magenta, Color.Yellow, Color.Black);
                break;
            case DocumentColorKind.Spot:
                content.SetStrokeColor(Register(content), [Color.Tint]);
                break;
            default:
                content.SetStrokeColor(Color.Red, Color.Green, Color.Blue);
                break;
        }
    }

    /// <summary>The resource name of a spot colour's Separation: its ink's name in hexadecimal, so two inks never share one.</summary>
    public static string ResourceName(string ink) => "CS" + Convert.ToHexString(Encoding.UTF8.GetBytes(ink));

    /// <summary>
    ///     The Separation (ISO 32000-1 §8.6.6.4): the ink, DeviceCMYK as its alternate, and a type 2 function from no ink to
    ///     the CMYK at full tint.
    /// </summary>
    public PdfArray Separation() => new(
        new PdfName("Separation"),
        new PdfName(Color.SpotName!),
        new PdfName("DeviceCMYK"),
        new PdfDictionary()
            .Set("FunctionType", 2)
            .Set("Domain", PdfArray.OfNumbers(0, 1))
            .Set("C0", PdfArray.OfNumbers(0, 0, 0, 0))
            .Set("C1", PdfArray.OfNumbers(Color.Cyan, Color.Magenta, Color.Yellow, Color.Black))
            .Set("N", 1));

    /// <summary>
    ///     Takes a colour space a stream names under <paramref name="name" /> into <paramref name="spaces" />. Two spot
    ///     colours of one ink with different alternates fail the render: the file could only print one of them.
    /// </summary>
    public static void Add(Dictionary<string, PdfObject> spaces, string name, PdfObject definition)
    {
        if (!spaces.TryGetValue(name, out var known))
        {
            spaces[name] = definition;
            return;
        }

        if (!Bytes(known).AsSpan().SequenceEqual(Bytes(definition)))
        {
            var ink = definition is PdfArray { Count: > 1 } separation && separation[1] is PdfName inkName ? inkName.Value : name;
            throw new PdfRenderException($"The spot colour '{ink}' is given two different CMYK alternates: one ink prints one colour.");
        }
    }

    private string Register(ContentStreamBuilder content)
    {
        var name = ResourceName(Color.SpotName!);
        Add(content.ColourSpaces, name, Separation());
        return name;
    }

    private static byte[] Bytes(PdfObject value)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        value.WriteTo(buffer);
        return buffer.WrittenSpan.ToArray();
    }
}
