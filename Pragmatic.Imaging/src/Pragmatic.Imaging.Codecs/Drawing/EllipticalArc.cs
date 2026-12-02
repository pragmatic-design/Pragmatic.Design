using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     SVG's endpoint arc as cubic Béziers: the centre worked out as SVG 1.1's implementation notes do (F.6.5, with the
///     radii scaled up by F.6.6 when they cannot reach), then one cubic per quarter turn or less.
/// </summary>
internal static class EllipticalArc
{
    public static void Append(VectorPath path, Vector2 from, float radiusX, float radiusY, float degrees, bool largeArc, bool sweep, Vector2 to)
    {
        if (from == to)
            return;
        double rx = Math.Abs(radiusX);
        double ry = Math.Abs(radiusY);
        if (rx == 0 || ry == 0)
        {
            path.AddLine(to);
            return;
        }

        var phi = degrees * Math.PI / 180;
        var (sin, cos) = Math.SinCos(phi);
        var halfX = (from.X - to.X) / 2.0;
        var halfY = (from.Y - to.Y) / 2.0;
        var x1 = cos * halfX + sin * halfY;
        var y1 = -sin * halfX + cos * halfY;

        var lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
        if (lambda > 1)
        {
            rx *= Math.Sqrt(lambda);
            ry *= Math.Sqrt(lambda);
        }

        var numerator = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
        var denominator = rx * rx * y1 * y1 + ry * ry * x1 * x1;
        var factor = Math.Sqrt(Math.Max(0, numerator / denominator)) * (largeArc == sweep ? -1 : 1);
        var centreX1 = factor * rx * y1 / ry;
        var centreY1 = -factor * ry * x1 / rx;
        var centreX = cos * centreX1 - sin * centreY1 + (from.X + to.X) / 2.0;
        var centreY = sin * centreX1 + cos * centreY1 + (from.Y + to.Y) / 2.0;

        var start = Math.Atan2((y1 - centreY1) / ry, (x1 - centreX1) / rx);
        var end = Math.Atan2((-y1 - centreY1) / ry, (-x1 - centreX1) / rx);
        var turn = end - start;
        if (sweep && turn < 0)
            turn += 2 * Math.PI;
        else if (!sweep && turn > 0)
            turn -= 2 * Math.PI;

        var segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(turn) / (Math.PI / 2) - 1e-9));
        var step = turn / segments;
        var k = 4.0 / 3.0 * Math.Tan(step / 4);
        var angle = start;
        for (var i = 0; i < segments; i++)
        {
            var next = angle + step;
            var (s0, c0) = Math.SinCos(angle);
            var (s1, c1) = Math.SinCos(next);
            var first = Map(c0 - k * s0, s0 + k * c0);
            var second = Map(c1 + k * s1, s1 - k * c1);
            var point = i == segments - 1 ? to : Map(c1, s1);
            path.AddCubic(first, second, point);
            angle = next;
        }

        // A point on the unit circle, onto the ellipse: scaled by the radii, turned, and moved to the centre.
        Vector2 Map(double x, double y) => new((float)(centreX + cos * rx * x - sin * ry * y), (float)(centreY + sin * rx * x + cos * ry * y));
    }
}
