using System.Numerics;
using Pragmatic.Pdf.Rendering.Functions;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     The data of a mesh shading's stream (ISO 32000-1 §8.7.4.5.5 to §8.7.4.5.8) read a field at a time: flags, coordinates
///     and colour components, each an unsigned integer of its stated bits, most significant first, mapped through the
///     <c>/Decode</c> array. A colour is converted to RGB as it is read: one parametric value through the function, or the
///     space's components. Reading past the end gives false, and the mesh ends there.
/// </summary>
internal sealed class MeshStream(ReadOnlyMemory<byte> data, int coordinateBits, int componentBits, int flagBits, float[] decode, RenderColourSpace space,
    PdfFunction? function)
{
    private long _bit;

    /// <summary>Components of a colour as stored: one with a function, the space's otherwise.</summary>
    public int ColourComponents { get; } = function is null ? space.Components : 1;

    public bool AtEnd => (_bit + 7) / 8 >= data.Length;

    public bool Flag(out int flag)
    {
        flag = 0;
        if (!Read(flagBits, out var value))
            return false;
        flag = (int)value;
        return true;
    }

    public bool Point(out Vector2 point)
    {
        point = default;
        if (!Read(coordinateBits, out var x) || !Read(coordinateBits, out var y))
            return false;
        point = new Vector2(Map(x, coordinateBits, 0), Map(y, coordinateBits, 1));
        return true;
    }

    public bool Colour(out Vector3 rgb)
    {
        rgb = default;
        Span<float> components = stackalloc float[PdfFunction.MaxArity];
        for (var c = 0; c < ColourComponents; c++)
        {
            if (!Read(componentBits, out var value))
                return false;
            components[c] = Map(value, componentBits, 2 + c);
        }

        if (function is not null)
        {
            Span<float> t = [components[0]];
            function.Evaluate(t, components);
        }

        var colour = space.ToRgba(components[..space.Components]);
        rgb = new Vector3(colour.R, colour.G, colour.B);
        return true;
    }

    /// <summary>Skips to the next whole byte, where each vertex of a triangle mesh and each patch starts.</summary>
    public void Align() => _bit = (_bit + 7) & ~7L;

    // The value's place between the decode pair of field `pair`; a missing pair leaves the raw value.
    private float Map(ulong value, int bits, int pair)
    {
        var maximum = bits >= 32 ? uint.MaxValue : (1UL << bits) - 1;
        if (2 * pair + 1 >= decode.Length)
            return value;
        return decode[2 * pair] + (float)((double)value * (decode[2 * pair + 1] - decode[2 * pair]) / maximum);
    }

    private bool Read(int bits, out ulong value)
    {
        value = 0;
        var span = data.Span;
        if ((_bit + bits + 7) / 8 > span.Length)
            return false;
        for (var b = 0; b < bits; b++, _bit++)
            value = (value << 1) | (uint)((span[(int)(_bit >> 3)] >> (7 - (int)(_bit & 7))) & 1);
        return true;
    }
}
