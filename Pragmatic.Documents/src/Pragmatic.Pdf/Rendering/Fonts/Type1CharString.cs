using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A Type 1 charstring (Adobe Type 1 Font Format §6) run into a path: the side bearing that places the glyph, the path
///     operators and their shorthands, subroutines, <c>div</c>, flex and hint replacement through the standard OtherSubrs
///     0 to 3 (§8), and <c>seac</c> returned for the caller to compose. Hints are read past.
/// </summary>
internal sealed class Type1CharString
{
    // The format's own limits: 24 operands and subroutines nested 10 deep. The operator count bounds a program whose
    // subroutines call each other into an explosion of work.
    private const int MostOperands = 24;
    private const int MostDepth = 10;
    private const int MostOperators = 1 << 16;

    private readonly VectorPath _path;
    private readonly Matrix3x2 _transform;
    private readonly IReadOnlyDictionary<int, byte[]> _subroutines;
    private readonly float[] _stack = new float[MostOperands];
    private readonly Stack<float> _postScript = new();
    private readonly List<Vector2> _flex = new(7);
    private int _count;
    private int _operators;
    private Vector2 _point;
    private bool _open;
    private bool _flexing;
    private (float Dx, float Dy, int Base, int Accent)? _accented;

    private Type1CharString(VectorPath path, Matrix3x2 transform, IReadOnlyDictionary<int, byte[]> subroutines)
    {
        _path = path;
        _transform = transform;
        _subroutines = subroutines;
    }

    /// <summary>
    ///     Runs <paramref name="charString" />, already decrypted, into <paramref name="path" />, each point in glyph units
    ///     mapped through <paramref name="transform" />; returns the accented character a <c>seac</c> asks for, its accent's
    ///     offset already less its side bearing.
    /// </summary>
    /// <exception cref="FontFormatException">Thrown for a charstring that overflows its stack, calls a subroutine that is not there, or runs too long.</exception>
    public static (float Dx, float Dy, int Base, int Accent)? Run(ReadOnlySpan<byte> charString, VectorPath path, Matrix3x2 transform,
        IReadOnlyDictionary<int, byte[]> subroutines)
    {
        var interpreter = new Type1CharString(path, transform, subroutines);
        interpreter.Execute(charString, 0);
        interpreter.CloseContour();
        return interpreter._accented;
    }

    // True when the charstring ended (endchar or seac), in this routine or one it called.
    private bool Execute(ReadOnlySpan<byte> code, int depth)
    {
        if (depth > MostDepth)
            throw new FontFormatException($"A charstring nests its subroutines deeper than {MostDepth}.");
        var i = 0;
        while (i < code.Length)
        {
            var b = code[i];
            if (b >= 32)
            {
                Push(ReadNumber(code, ref i));
                continue;
            }

            if (++_operators > MostOperators)
                throw new FontFormatException("A charstring runs longer than any glyph needs.");
            i++;
            switch (b)
            {
                case 1: // hstem
                case 3: // vstem
                    break;
                case 4: // vmoveto
                    MoveBy(0, Arg(0));
                    break;
                case 5: // rlineto
                    LineBy(Arg(0), Arg(1));
                    break;
                case 6: // hlineto
                    LineBy(Arg(0), 0);
                    break;
                case 7: // vlineto
                    LineBy(0, Arg(0));
                    break;
                case 8: // rrcurveto
                    CurveBy(Arg(0), Arg(1), Arg(2), Arg(3), Arg(4), Arg(5));
                    break;
                case 9: // closepath
                    CloseContour();
                    break;
                case 10: // callsubr
                {
                    var index = (int)Pop();
                    if (!_subroutines.TryGetValue(index, out var routine))
                        throw new FontFormatException($"A charstring calls subroutine {index}, which the font does not have.");
                    if (Execute(routine, depth + 1))
                        return true;
                    continue; // the routine left its operands on the stack for what follows
                }

                case 11: // return
                    return false;
                case 13: // hsbw: sbx wx
                    _point = new Vector2(Arg(0), 0);
                    break;
                case 14: // endchar
                    return true;
                case 21: // rmoveto
                    MoveBy(Arg(0), Arg(1));
                    break;
                case 22: // hmoveto
                    MoveBy(Arg(0), 0);
                    break;
                case 30: // vhcurveto: dy1 dx2 dy2 dx3
                    CurveBy(0, Arg(0), Arg(1), Arg(2), Arg(3), 0);
                    break;
                case 31: // hvcurveto: dx1 dx2 dy2 dy3
                    CurveBy(Arg(0), 0, Arg(1), Arg(2), 0, Arg(3));
                    break;
                case 12:
                    if (i >= code.Length)
                        return true;
                    if (Escape(code[i++], depth))
                        return true;
                    if (code[i - 1] is 12 or 16 or 17)
                        continue; // div, callothersubr and pop leave their results for the next operator
                    break;
                default:
                    throw new FontFormatException($"A charstring uses operator {b}, which the format does not have.");
            }

            _count = 0;
        }

        return false;
    }

    // True when the escape ends the glyph (seac).
    private bool Escape(byte op, int depth)
    {
        switch (op)
        {
            case 0: // dotsection
            case 1: // vstem3
            case 2: // hstem3
                break;
            case 6: // seac: asb adx ady bchar achar
                _accented = (Arg(1) - Arg(0), Arg(2), (int)Arg(3), (int)Arg(4));
                return true;
            case 7: // sbw: sbx sby wx wy
                _point = new Vector2(Arg(0), Arg(1));
                break;
            case 12: // div
            {
                var divisor = Pop();
                var dividend = Pop();
                Push(divisor == 0 ? 0 : dividend / divisor);
                return false;
            }

            case 16: // callothersubr: args… count number
                CallOtherSubr((int)Pop(), (int)Pop());
                return false;
            case 17: // pop: a value an OtherSubr left on the PostScript stack
                Push(_postScript.Count > 0 ? _postScript.Pop() : 0);
                return false;
            case 33: // setcurrentpoint
                _point = new Vector2(Arg(0), Arg(1));
                break;
            default:
                throw new FontFormatException($"A charstring uses escaped operator 12 {op}, which the format does not have.");
        }

        _count = 0;
        return false;
    }

    // The standard OtherSubrs (§8): 1 starts flex, 2 marks a flex point (the rmoveto before it already recorded it), 0 ends
    // flex with its seven points drawn as two curves, 3 is hint replacement. Any other has its arguments handed back to
    // the pops after it, which is what a font that does not need its effect expects.
    private void CallOtherSubr(int number, int argumentCount)
    {
        argumentCount = Math.Clamp(argumentCount, 0, _count);
        var arguments = new float[argumentCount];
        for (var k = argumentCount - 1; k >= 0; k--)
            arguments[k] = Pop();
        switch (number)
        {
            case 1:
                _flexing = true;
                _flex.Clear();
                return;
            case 2:
                return;
            case 0 when _flexing && _flex.Count >= 7 && argumentCount >= 3:
                _flexing = false;
                Curve(_flex[1], _flex[2], _flex[3]);
                Curve(_flex[4], _flex[5], _flex[6]);
                _postScript.Push(arguments[2]);
                _postScript.Push(arguments[1]);
                return;
            case 3:
                _postScript.Push(3);
                return;
        }

        _flexing = false;
        for (var k = argumentCount - 1; k >= 0; k--)
            _postScript.Push(arguments[k]);
    }

    private void MoveBy(float dx, float dy)
    {
        _point += new Vector2(dx, dy);
        if (_flexing)
        {
            _flex.Add(_point);
            return;
        }

        CloseContour();
        var p = Vector2.Transform(_point, _transform);
        _path.MoveTo(p.X, p.Y);
        _open = true;
    }

    private void LineBy(float dx, float dy)
    {
        EnsureOpen();
        _point += new Vector2(dx, dy);
        var p = Vector2.Transform(_point, _transform);
        _path.LineTo(p.X, p.Y);
    }

    private void CurveBy(float dxa, float dya, float dxb, float dyb, float dxc, float dyc)
    {
        var a = _point + new Vector2(dxa, dya);
        var b = a + new Vector2(dxb, dyb);
        Curve(a, b, b + new Vector2(dxc, dyc));
    }

    private void Curve(Vector2 a, Vector2 b, Vector2 end)
    {
        EnsureOpen();
        _point = end;
        var (pa, pb, pc) = (Vector2.Transform(a, _transform), Vector2.Transform(b, _transform), Vector2.Transform(end, _transform));
        _path.CubicTo(pa.X, pa.Y, pb.X, pb.Y, pc.X, pc.Y);
    }

    // A drawing operator after closepath with no moveto starts its contour where the last one ended.
    private void EnsureOpen()
    {
        if (_open)
            return;
        var p = Vector2.Transform(_point, _transform);
        _path.MoveTo(p.X, p.Y);
        _open = true;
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

    private float Pop() => _count > 0 ? _stack[--_count] : throw new FontFormatException("A charstring operator has too few operands.");

    private static float ReadNumber(ReadOnlySpan<byte> code, ref int i)
    {
        var b = code[i];
        if (b <= 246)
        {
            i++;
            return b - 139;
        }

        if (b == 255)
        {
            if (i + 5 > code.Length)
                throw new FontFormatException("A charstring ends inside a number.");
            i += 5;
            return (code[i - 4] << 24) | (code[i - 3] << 16) | (code[i - 2] << 8) | code[i - 1];
        }

        if (i + 2 > code.Length)
            throw new FontFormatException("A charstring ends inside a number.");
        i += 2;
        return b <= 250 ? (b - 247) * 256 + code[i - 1] + 108 : -(b - 251) * 256 - code[i - 1] - 108;
    }
}
