using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     The <c>d</c> attribute of a path, as SVG's path grammar reads it: each command with its implicit repeats, a moveto's
///     extra pairs as linetos, the smooth curves reflecting the last control point. At the first error the path stops, and
///     what was read before it is drawn, as the specification asks.
/// </summary>
internal static class SvgPathData
{
    public static VectorPath Parse(string? data)
    {
        var path = new VectorPath();
        if (string.IsNullOrWhiteSpace(data))
            return path;

        var scanner = new SvgScanner(data);
        var current = Vector2.Zero;
        var start = Vector2.Zero;
        // The control point a smooth curve reflects: the last cubic's second, or the last quadratic's.
        var lastControl = Vector2.Zero;
        var previous = '\0';
        var command = '\0';
        scanner.SkipSpaces();
        // A path must start with a moveto.
        if (scanner.AtEnd || (scanner.Current != 'M' && scanner.Current != 'm'))
            return path;

        while (true)
        {
            scanner.SkipSpaces();
            if (scanner.AtEnd)
                break;
            var c = scanner.Current;
            if (char.IsAsciiLetter(c))
            {
                if ("MmLlHhVvCcSsQqTtAaZz".IndexOf(c) < 0)
                    break;
                command = c;
                scanner.Position++;
            }
            else if (command is '\0' or 'Z' or 'z')
            {
                // Numbers with no command before them, or after a closepath, end the path.
                break;
            }

            var relative = char.IsAsciiLetterLower(command);
            var origin = relative ? current : Vector2.Zero;
            switch (char.ToUpperInvariant(command))
            {
                case 'Z':
                    path.Close();
                    current = start;
                    lastControl = current;
                    previous = 'Z';
                    scanner.SkipSeparator();
                    continue;

                case 'M':
                    if (!Pair(ref scanner, out var m))
                        return path;
                    current = origin + m;
                    start = current;
                    path.MoveTo(current.X, current.Y);
                    // The pairs after a moveto are linetos.
                    command = relative ? 'l' : 'L';
                    break;

                case 'L':
                    if (!Pair(ref scanner, out var l))
                        return path;
                    current = origin + l;
                    path.LineTo(current.X, current.Y);
                    break;

                case 'H':
                    if (!scanner.TryNumber(out var h))
                        return path;
                    current = new Vector2((relative ? current.X : 0) + h, current.Y);
                    path.LineTo(current.X, current.Y);
                    break;

                case 'V':
                    if (!scanner.TryNumber(out var v))
                        return path;
                    current = new Vector2(current.X, (relative ? current.Y : 0) + v);
                    path.LineTo(current.X, current.Y);
                    break;

                case 'C':
                {
                    if (!Pair(ref scanner, out var c1) || !Pair(ref scanner, out var c2) || !Pair(ref scanner, out var end))
                        return path;
                    c1 += origin;
                    c2 += origin;
                    end += origin;
                    path.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
                    lastControl = c2;
                    current = end;
                    break;
                }

                case 'S':
                {
                    if (!Pair(ref scanner, out var c2) || !Pair(ref scanner, out var end))
                        return path;
                    var c1 = previous is 'C' or 'S' ? 2 * current - lastControl : current;
                    c2 += origin;
                    end += origin;
                    path.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
                    lastControl = c2;
                    current = end;
                    break;
                }

                case 'Q':
                {
                    if (!Pair(ref scanner, out var q) || !Pair(ref scanner, out var end))
                        return path;
                    q += origin;
                    end += origin;
                    path.QuadraticTo(q.X, q.Y, end.X, end.Y);
                    lastControl = q;
                    current = end;
                    break;
                }

                case 'T':
                {
                    if (!Pair(ref scanner, out var end))
                        return path;
                    var q = previous is 'Q' or 'T' ? 2 * current - lastControl : current;
                    end += origin;
                    path.QuadraticTo(q.X, q.Y, end.X, end.Y);
                    lastControl = q;
                    current = end;
                    break;
                }

                case 'A':
                {
                    if (!scanner.TryNumber(out var rx)
                        || !Separator(ref scanner) || !scanner.TryNumber(out var ry)
                        || !Separator(ref scanner) || !scanner.TryNumber(out var rotation)
                        || !Separator(ref scanner) || !scanner.TryFlag(out var large)
                        || !Separator(ref scanner) || !scanner.TryFlag(out var sweep)
                        || !Separator(ref scanner) || !Pair(ref scanner, out var end))
                        return path;
                    end += origin;
                    if (end != current)
                        path.ArcTo(MathF.Abs(rx), MathF.Abs(ry), rotation, large, sweep, end.X, end.Y);
                    current = end;
                    break;
                }
            }

            previous = char.ToUpperInvariant(command);
            scanner.SkipSeparator();
        }

        return path;
    }

    private static bool Pair(ref SvgScanner scanner, out Vector2 point)
    {
        point = default;
        if (!scanner.TryNumber(out var x))
            return false;
        scanner.SkipSeparator();
        if (!scanner.TryNumber(out var y))
            return false;
        point = new Vector2(x, y);
        return true;
    }

    private static bool Separator(ref SvgScanner scanner)
    {
        scanner.SkipSeparator();
        return true;
    }
}
