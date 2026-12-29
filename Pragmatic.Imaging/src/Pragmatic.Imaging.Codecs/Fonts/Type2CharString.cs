using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     A Type 2 charstring (Adobe Technical Note #5177) run into a path: the operand stack, the path operators with their
///     horizontal and vertical shorthands, flex as its two curves, hints read only to count the stems a hint mask covers,
///     and local and global subroutines with their bias. The optional width before the first stack-clearing operator is
///     read and dropped: the advance comes from <c>hmtx</c>. The arithmetic and storage operators, deprecated and absent from
///     the fonts in use, are refused.
/// </summary>
internal sealed class Type2CharString
{
    // The format's own limits: an argument stack of 48 and subroutines nested 10 deep.
    private const int MostOperands = 48;
    private const int MostDepth = 10;

    private readonly VectorPath _path;
    private readonly Matrix3x2 _transform;
    private readonly ReadOnlyMemory<byte> _globalData;
    private readonly IReadOnlyList<(int Start, int End)> _global;
    private readonly ReadOnlyMemory<byte> _localData;
    private readonly IReadOnlyList<(int Start, int End)> _local;
    private readonly float[] _stack = new float[MostOperands];
    private int _count;
    private Vector2 _point;
    private bool _open;
    private int _stems;
    private bool _widthRead;

    private Type2CharString(VectorPath path, Matrix3x2 transform, ReadOnlyMemory<byte> globalData, IReadOnlyList<(int, int)> global,
        ReadOnlyMemory<byte> localData, IReadOnlyList<(int, int)> local)
    {
        _path = path;
        _transform = transform;
        _globalData = globalData;
        _global = global;
        _localData = localData;
        _local = local;
    }

    /// <summary>
    ///     Runs <paramref name="charString" /> into <paramref name="path" />, each point in font units mapped through
    ///     <paramref name="transform" />. Returns the accented character an <c>endchar</c> with four more operands asks for
    ///     (the base and accent as StandardEncoding codes, the accent's offset), for the caller to draw from the two glyphs.
    /// </summary>
    /// <exception cref="FontFormatException">Thrown for a charstring that overflows its stack, calls a subroutine that is not there, or uses an operator the format no longer has.</exception>
    public static (float Dx, float Dy, int Base, int Accent)? Run(ReadOnlySpan<byte> charString, VectorPath path, Matrix3x2 transform,
        ReadOnlyMemory<byte> globalData, IReadOnlyList<(int, int)> global, ReadOnlyMemory<byte> localData, IReadOnlyList<(int, int)> local)
    {
        var interpreter = new Type2CharString(path, transform, globalData, global, localData, local);
        interpreter.Execute(charString, 0);
        interpreter.CloseContour();
        return interpreter._accented;
    }

    private (float Dx, float Dy, int Base, int Accent)? _accented;

    // True when the charstring ended (endchar), in this routine or one it called.
    private bool Execute(ReadOnlySpan<byte> code, int depth)
    {
        if (depth > MostDepth)
            throw new FontFormatException($"A charstring nests its subroutines deeper than {MostDepth}.");
        var i = 0;
        while (i < code.Length)
        {
            var b = code[i];
            if (b >= 32 || b == 28)
            {
                Push(ReadNumber(code, ref i));
                continue;
            }

            i++;
            switch (b)
            {
                case 1: // hstem
                case 3: // vstem
                case 18: // hstemhm
                case 23: // vstemhm
                    Stems();
                    break;
                case 19: // hintmask
                case 20: // cntrmask
                    Stems();
                    i += (_stems + 7) / 8;
                    break;
                case 21: // rmoveto
                    Width(2);
                    MoveBy(Arg(0), Arg(1));
                    break;
                case 22: // hmoveto
                    Width(1);
                    MoveBy(Arg(0), 0);
                    break;
                case 4: // vmoveto
                    Width(1);
                    MoveBy(0, Arg(0));
                    break;
                case 5: // rlineto
                    for (var k = 0; k + 1 < _count; k += 2)
                        LineBy(_stack[k], _stack[k + 1]);
                    break;
                case 6: // hlineto
                case 7: // vlineto
                    var horizontal = b == 6;
                    for (var k = 0; k < _count; k++, horizontal = !horizontal)
                        LineBy(horizontal ? _stack[k] : 0, horizontal ? 0 : _stack[k]);
                    break;
                case 8: // rrcurveto
                    for (var k = 0; k + 5 < _count; k += 6)
                        CurveBy(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                    break;
                case 27: // hhcurveto: dy1? {dxa dxb dyb dxc}+
                {
                    var k = 0;
                    var dy1 = _count % 4 == 1 ? _stack[k++] : 0;
                    for (; k + 3 < _count; k += 4, dy1 = 0)
                        CurveBy(_stack[k], dy1, _stack[k + 1], _stack[k + 2], _stack[k + 3], 0);
                    break;
                }

                case 26: // vvcurveto: dx1? {dya dxb dyb dyc}+
                {
                    var k = 0;
                    var dx1 = _count % 4 == 1 ? _stack[k++] : 0;
                    for (; k + 3 < _count; k += 4, dx1 = 0)
                        CurveBy(dx1, _stack[k], _stack[k + 1], _stack[k + 2], 0, _stack[k + 3]);
                    break;
                }

                case 31: // hvcurveto
                case 30: // vhcurveto
                    AlternatingCurves(b == 31);
                    break;
                case 24: // rcurveline: {curve}+ line
                {
                    var k = 0;
                    for (; k + 7 < _count; k += 6)
                        CurveBy(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                    LineBy(_stack[k], _stack[k + 1]);
                    break;
                }

                case 25: // rlinecurve: {line}+ curve
                {
                    var k = 0;
                    for (; k + 7 < _count; k += 2)
                        LineBy(_stack[k], _stack[k + 1]);
                    CurveBy(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                    break;
                }

                case 10: // callsubr
                case 29: // callgsubr
                {
                    var local = b == 10;
                    var routines = local ? _local : _global;
                    var index = (int)Pop() + Bias(routines.Count);
                    if ((uint)index >= (uint)routines.Count)
                        throw new FontFormatException($"A charstring calls subroutine {index} of {routines.Count}.");
                    var (start, end) = routines[index];
                    var data = (local ? _localData : _globalData).Span;
                    if (Execute(data[start..end], depth + 1))
                        return true;
                    continue; // the routine left its operands on the stack for what follows
                }

                case 11: // return
                    return false;
                case 14: // endchar
                    // Four more operands are the deprecated seac accented character, which fonts converted from Type 1 (a
                    // PDF's Type1C programs among them) still use: the caller composes it.
                    Width(_count is 1 or 5 ? 0 : _count);
                    if (_count >= 4)
                        _accented = (_stack[_count - 4], _stack[_count - 3], (int)_stack[_count - 2], (int)_stack[_count - 1]);
                    return true;
                case 12:
                    Escape(code[i++]);
                    break;
                default:
                    throw new FontFormatException($"A charstring uses operator {b}, which the format does not have.");
            }

            _count = 0;
        }

        return false;
    }

    private void Escape(byte op)
    {
        switch (op)
        {
            case 35: // flex: dx1 dy1 dx2 dy2 dx3 dy3 dx4 dy4 dx5 dy5 dx6 dy6 fd
                CurveBy(Arg(0), Arg(1), Arg(2), Arg(3), Arg(4), Arg(5));
                CurveBy(Arg(6), Arg(7), Arg(8), Arg(9), Arg(10), Arg(11));
                break;
            case 34: // hflex: dx1 dx2 dy2 dx3 dx4 dx5 dx6
                CurveBy(Arg(0), 0, Arg(1), Arg(2), Arg(3), 0);
                CurveBy(Arg(4), 0, Arg(5), -Arg(2), Arg(6), 0);
                break;
            case 36: // hflex1: dx1 dy1 dx2 dy2 dx3 dx4 dx5 dy5 dx6
                CurveBy(Arg(0), Arg(1), Arg(2), Arg(3), Arg(4), 0);
                CurveBy(Arg(5), 0, Arg(6), Arg(7), Arg(8), -(Arg(1) + Arg(3) + Arg(7)));
                break;
            case 37: // flex1: dx1 dy1 dx2 dy2 dx3 dy3 dx4 dy4 dx5 dy5 d6
            {
                var dx = Arg(0) + Arg(2) + Arg(4) + Arg(6) + Arg(8);
                var dy = Arg(1) + Arg(3) + Arg(5) + Arg(7) + Arg(9);
                var horizontal = Math.Abs(dx) > Math.Abs(dy);
                CurveBy(Arg(0), Arg(1), Arg(2), Arg(3), Arg(4), Arg(5));
                CurveBy(Arg(6), Arg(7), Arg(8), Arg(9), horizontal ? Arg(10) : -dx, horizontal ? -dy : Arg(10));
                break;
            }

            default:
                throw new FontFormatException($"A charstring uses escaped operator 12 {op}, which this reader does not run.");
        }
    }

    // hvcurveto and vhcurveto: curves whose tangents alternate between horizontal and vertical, the last one free to end at
    // an angle by an odd operand left over.
    private void AlternatingCurves(bool horizontal)
    {
        var k = 0;
        while (k + 3 < _count)
        {
            var last = k + 4 == _count - 1 ? _stack[k + 4] : 0;
            if (horizontal)
                CurveBy(_stack[k], 0, _stack[k + 1], _stack[k + 2], last, _stack[k + 3]);
            else
                CurveBy(0, _stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], last);
            k += 4;
            horizontal = !horizontal;
        }
    }

    private void Stems()
    {
        Width(_count % 2 == 1 ? _count - 1 : _count);
        _stems += _count / 2;
    }

    // The width is the first operand of the first stack-clearing operator when there is one more than it takes.
    private void Width(int expected)
    {
        if (_widthRead)
            return;
        _widthRead = true;
        if (_count > expected && _count > 0)
        {
            Array.Copy(_stack, 1, _stack, 0, _count - 1);
            _count--;
        }
    }

    private void MoveBy(float dx, float dy)
    {
        CloseContour();
        _point += new Vector2(dx, dy);
        var p = Vector2.Transform(_point, _transform);
        _path.MoveTo(p.X, p.Y);
        _open = true;
    }

    private void LineBy(float dx, float dy)
    {
        _point += new Vector2(dx, dy);
        var p = Vector2.Transform(_point, _transform);
        _path.LineTo(p.X, p.Y);
    }

    private void CurveBy(float dxa, float dya, float dxb, float dyb, float dxc, float dyc)
    {
        var a = _point + new Vector2(dxa, dya);
        var b = a + new Vector2(dxb, dyb);
        _point = b + new Vector2(dxc, dyc);
        var (pa, pb, pc) = (Vector2.Transform(a, _transform), Vector2.Transform(b, _transform), Vector2.Transform(_point, _transform));
        _path.CubicTo(pa.X, pa.Y, pb.X, pb.Y, pc.X, pc.Y);
    }

    private void CloseContour()
    {
        if (_open)
            _path.Close();
        _open = false;
    }

    private float Arg(int index) => index < _count ? _stack[index] : throw new FontFormatException("A charstring operator has too few operands.");

    private void Push(float value)
    {
        if (_count == MostOperands)
            throw new FontFormatException($"A charstring pushes more than {MostOperands} operands.");
        _stack[_count++] = value;
    }

    private float Pop() => _count > 0 ? _stack[--_count] : throw new FontFormatException("A charstring calls a subroutine with no index.");

    private static float ReadNumber(ReadOnlySpan<byte> code, ref int i)
    {
        var b = code[i];
        switch (b)
        {
            case 28:
                i += 3;
                return (short)((code[i - 2] << 8) | code[i - 1]);
            case 255:
                i += 5;
                return ((code[i - 4] << 24) | (code[i - 3] << 16) | (code[i - 2] << 8) | code[i - 1]) / 65536f;
            case <= 246:
                i++;
                return b - 139;
            case <= 250:
                i += 2;
                return (b - 247) * 256 + code[i - 1] + 108;
            default:
                i += 2;
                return -(b - 251) * 256 - code[i - 1] - 108;
        }
    }

    // Subroutine numbers are stored less a bias that depends on how many there are.
    private static int Bias(int count) => count < 1240 ? 107 : count < 33900 ? 1131 : 32768;
}
