using System.Numerics;
using System.Runtime.CompilerServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     Reads a shading dictionary or stream (ISO 32000-1 §8.7.4.5, Table 78) into a <see cref="Shading" />: its colour space,
///     background and bounds, and the entries of its type. Null for a shading this renderer cannot draw: an unknown type, a
///     space it does not know or that is a pattern, a function or coordinates missing; the shading is then left out.
/// </summary>
internal static class ShadingReader
{
    // A mesh is read once and kept with its object: a page may paint the same shading many times.
    private static readonly ConditionalWeakTable<PdfDictionary, Shading> Read = [];

    public static Shading? Load(PdfDocumentReader reader, PdfObject? value, PdfDictionary? resources)
    {
        if (reader.Resolve(value) is not PdfDictionary dictionary)
            return null;
        if (Read.TryGetValue(dictionary, out var known))
            return known;
        Shading? shading;
        try
        {
            shading = FromDictionary(reader, dictionary, resources);
        }
        catch (PdfReadException)
        {
            shading = null; // a mesh whose data does not decode is left out
        }

        if (shading is not null)
            Read.AddOrUpdate(dictionary, shading);
        return shading;
    }

    private static Shading? FromDictionary(PdfDocumentReader reader, PdfDictionary dictionary, PdfDictionary? resources)
    {
        if (RenderColourSpace.Resolve(reader, dictionary["ColorSpace"] ?? dictionary["CS"], resources) is not { } space
            || space.Kind == RenderColourSpaceKind.Pattern || space.Components == 0)
            return null;
        Rgba? background = null;
        if (PdfFunctions.Numbers(reader, dictionary["Background"]) is { } bg && bg.Length >= space.Components)
            background = space.ToRgba(bg);
        Vector4? box = PdfFunctions.Numbers(reader, dictionary["BBox"]) is { Length: 4 } b
            ? new Vector4(Math.Min(b[0], b[2]), Math.Min(b[1], b[3]), Math.Max(b[0], b[2]), Math.Max(b[1], b[3]))
            : null;
        var function = PdfFunctions.Load(reader, dictionary["Function"], arrays: true);
        if (function is not null && function.Outputs < space.Components)
            function = null;
        var type = (reader.Resolve(dictionary["ShadingType"]) as PdfNumber)?.Value;
        return type switch
        {
            1 when function is { Inputs: 2 } => Function(reader, dictionary, space, background, box, function),
            2 or 3 when function is { Inputs: 1 } => Parametric(reader, dictionary, space, background, box, function, type == 3),
            >= 4 and <= 7 when dictionary is PdfStream stream && (function is null || function.Inputs == 1) => Mesh(reader, stream, (int)type, space,
                background, box, function),
            _ => null,
        };
    }

    private static FunctionShading Function(PdfDocumentReader reader, PdfDictionary dictionary, RenderColourSpace space, Rgba? background, Vector4? box,
        PdfFunction function)
    {
        var domain = PdfFunctions.Numbers(reader, dictionary["Domain"]) is { Length: 4 } d ? new Vector4(d[0], d[2], d[1], d[3]) : new Vector4(0, 0, 1, 1);
        var matrix = PdfFunctions.Numbers(reader, dictionary["Matrix"]) is { Length: 6 } m
            ? new Matrix3x2(m[0], m[1], m[2], m[3], m[4], m[5])
            : Matrix3x2.Identity;
        return new FunctionShading(space, background, box, function, domain, matrix);
    }

    private static Shading? Parametric(PdfDocumentReader reader, PdfDictionary dictionary, RenderColourSpace space, Rgba? background, Vector4? box,
        PdfFunction function, bool radial)
    {
        var coords = PdfFunctions.Numbers(reader, dictionary["Coords"]);
        var domain = PdfFunctions.Numbers(reader, dictionary["Domain"]) is { Length: 2 } d ? d : [0f, 1f];
        var extend = reader.Resolve(dictionary["Extend"]) is PdfArray { Count: 2 } e ? e : null;
        var extendStart = extend is not null && reader.Resolve(extend[0]) is PdfBoolean { Value: true };
        var extendEnd = extend is not null && reader.Resolve(extend[1]) is PdfBoolean { Value: true };
        if (!radial)
            return coords is { Length: 4 }
                ? new AxialShading(space, background, box, function, new Vector2(coords[0], coords[1]), new Vector2(coords[2], coords[3]), domain[0], domain[1],
                    extendStart, extendEnd)
                : null;
        return coords is { Length: 6 } && coords[2] >= 0 && coords[5] >= 0
            ? new RadialShading(space, background, box, function, new Vector2(coords[0], coords[1]), coords[2], new Vector2(coords[3], coords[4]), coords[5],
                domain[0], domain[1], extendStart, extendEnd)
            : null;
    }

    private static Shading? Mesh(PdfDocumentReader reader, PdfStream stream, int type, RenderColourSpace space, Rgba? background, Vector4? box,
        PdfFunction? function)
    {
        var coordinateBits = stream.IntegerOf("BitsPerCoordinate", 0);
        var componentBits = stream.IntegerOf("BitsPerComponent", 0);
        var flagBits = type == 5 ? 0 : stream.IntegerOf("BitsPerFlag", 0);
        var colours = function is null ? space.Components : 1;
        if (coordinateBits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32) || componentBits is not (1 or 2 or 4 or 8 or 12 or 16)
            || (type != 5 && flagBits is not (2 or 4 or 8)) || PdfFunctions.Numbers(reader, stream["Decode"]) is not { } decode
            || decode.Length < 4 + 2 * colours)
            return null;

        var data = new MeshStream(stream.Decode(), coordinateBits, componentBits, flagBits, decode, space, function);
        switch (type)
        {
            case 4:
                return new TriangleMeshShading(space, background, box, TriangleMeshShading.FreeForm(data));
            case 5:
                var perRow = stream.IntegerOf("VerticesPerRow", 0);
                return perRow >= 2 ? new TriangleMeshShading(space, background, box, TriangleMeshShading.Lattice(data, perRow)) : null;
            default:
                return new PatchMeshShading(space, background, box, PatchMeshShading.Read(data, tensor: type == 7));
        }
    }
}
