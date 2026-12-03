using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Fonts;

// A glyph's outline: its charstring run through the Type 2 interpreter, with the global subroutines and the local ones of
// the font dictionary the glyph belongs to.
internal sealed partial class CffFont
{
    private List<(int Start, int End)>? _globalRoutines;
    private List<(int Start, int End)>?[]? _localRoutines;

    /// <summary>Add the outline of <paramref name="glyph" /> to <paramref name="path" />, each point in font units (y up) mapped through <paramref name="transform" />.</summary>
    /// <exception cref="FontFormatException">Thrown for a charstring the interpreter cannot run.</exception>
    public void AppendOutline(ushort glyph, VectorPath path, Matrix3x2 transform)
    {
        if (glyph >= GlyphCount)
            return;
        var data = _data.Span;
        if (_globalRoutines is null)
        {
            var position = _globalSubrs.Offset;
            _globalRoutines = ReadIndex(data, ref position);
            _localRoutines = new List<(int, int)>?[_privates.Length];
        }

        var fd = Math.Min(_fdSelect[glyph], _privates.Length - 1);
        var subrs = _privates[fd].Subrs;
        if (_localRoutines![fd] is null)
        {
            var position = 0;
            _localRoutines[fd] = subrs.Length > 0 ? ReadIndex(subrs, ref position) : [];
        }

        var (start, end) = _charStrings[glyph];
        Type2CharString.Run(data[start..end], path, transform, _data, _globalRoutines, subrs, _localRoutines[fd]!);
    }
}
