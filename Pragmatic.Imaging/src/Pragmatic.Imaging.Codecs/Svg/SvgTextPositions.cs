using System.Globalization;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     The <c>x</c>, <c>y</c>, <c>dx</c>, <c>dy</c> and <c>rotate</c> lists of a text element or <c>tspan</c>, in user
///     units, and how many of the text's characters the element has had so far, which is the index into them of its next.
/// </summary>
internal sealed class SvgTextPositions
{
    private readonly float[] _x;
    private readonly float[] _y;
    private readonly float[] _dx;
    private readonly float[] _dy;
    private readonly float[] _rotate;

    public SvgTextPositions(SvgFrame frame, SvgState state)
    {
        _x = Lengths(frame, "x", state.ViewportWidth);
        _y = Lengths(frame, "y", state.ViewportHeight);
        _dx = Lengths(frame, "dx", state.ViewportWidth);
        _dy = Lengths(frame, "dy", state.ViewportHeight);
        _rotate = Angles(frame.Attribute("rotate"));
    }

    public int Seen { get; set; }

    public float? X(int index) => index < _x.Length ? _x[index] : null;

    public float? Y(int index) => index < _y.Length ? _y[index] : null;

    public float? Dx(int index) => index < _dx.Length ? _dx[index] : null;

    public float? Dy(int index) => index < _dy.Length ? _dy[index] : null;

    /// <summary>The angle of a character: its own value, or the list's last for a character past the end.</summary>
    public float? Rotate(int index) => _rotate.Length == 0 ? null : _rotate[Math.Min(index, _rotate.Length - 1)];

    private static float[] Lengths(SvgFrame frame, string name, float percentOf)
    {
        if (SvgLength.ParseList(frame.Attribute(name)) is not { } lengths)
            return [];
        var values = new float[lengths.Count];
        for (var i = 0; i < values.Length; i++)
            values[i] = lengths[i].Resolve(frame.FontSize, percentOf, frame.RootFontSize);
        return values;
    }

    // A list of numbers; an invalid one makes the whole list none.
    private static float[] Angles(string? text)
    {
        if (text is null)
            return [];
        var words = text.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var values = new float[words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            if (!float.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !float.IsFinite(values[i]))
                return [];
        }

        return values;
    }
}
