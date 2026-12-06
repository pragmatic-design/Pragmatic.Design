using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Whether a path can overlap itself, judged from its lines in the order they come: each contour convex, and no two
///     contours within a pixel of each other's bounds, and it cannot. Then no row of it needs <see cref="OverlapCoverage" />,
///     and the rasterizer skips the search (#1098).
/// </summary>
/// <remarks>
///     A contour starts where a line does not start at the end of the one before. It is convex when it turns one way only
///     and its direction goes up and down once each: the second rules out a star, which turns one way too but winds twice.
///     A contour left open, or anything this does not recognise, counts as one that may overlap: the search then decides,
///     as it would without the survey.
/// </remarks>
internal struct ContourSurvey
{
    // Below this, a turn is a straight continuation: the lines of a flattened curve meet at angles this small.
    private const float Straight = 1e-6f;

    // Past this many contours the pairs of bounds are not compared, and the search decides: the comparison goes as the square.
    private const int ManyContours = 256;

    private float[] _boxes;
    private int _contours;
    private bool _mayOverlap;

    private bool _open;
    private Vector2 _start;
    private Vector2 _end;
    private Vector2 _firstDirection;
    private Vector2 _lastDirection;
    private float _turn;
    private float _firstRise;
    private float _lastRise;
    private int _riseChanges;
    private Vector2 _min;
    private Vector2 _max;

    public static ContourSurvey Rent() => new() { _boxes = ArrayPool<float>.Shared.Rent(16) };

    public readonly void Return() => ArrayPool<float>.Shared.Return(_boxes);

    public void Add(Vector2 from, Vector2 to)
    {
        if (!_open || from != _end)
        {
            Close();
            (_open, _start, _min, _max) = (true, from, from, from);
            (_firstDirection, _lastDirection, _turn, _firstRise, _lastRise, _riseChanges) = (default, default, 0, 0, 0, 0);
        }

        _end = to;
        (_min, _max) = (Vector2.Min(_min, to), Vector2.Max(_max, to));
        var direction = to - from;
        if (direction == Vector2.Zero)
            return;
        if (_firstDirection == Vector2.Zero)
            _firstDirection = direction;
        else
            Turn(_lastDirection, direction);
        _lastDirection = direction;
        Rise(direction.Y);
    }

    /// <summary>Whether two parts of the lines added so far can share a pixel.</summary>
    public bool MayOverlap()
    {
        Close();
        if (_mayOverlap || _contours > ManyContours)
            return true;

        for (var i = 0; i < _contours; i++)
        {
            for (var j = i + 1; j < _contours; j++)
            {
                if (Near(i, j))
                    return true;
            }
        }

        return false;
    }

    private void Close()
    {
        if (!_open)
            return;
        _open = false;
        if (_end != _start || _firstDirection == Vector2.Zero)
        {
            _mayOverlap = true;
            return;
        }

        Turn(_lastDirection, _firstDirection);
        Rise(_firstRise);
        if (_riseChanges > 2)
            _mayOverlap = true;
        if (_mayOverlap)
            return;

        if (4 * (_contours + 1) > _boxes.Length)
        {
            var larger = ArrayPool<float>.Shared.Rent(_boxes.Length * 2);
            _boxes.AsSpan(0, 4 * _contours).CopyTo(larger);
            ArrayPool<float>.Shared.Return(_boxes);
            _boxes = larger;
        }

        (_boxes[4 * _contours], _boxes[4 * _contours + 1], _boxes[4 * _contours + 2], _boxes[4 * _contours + 3]) =
            (_min.X, _min.Y, _max.X, _max.Y);
        _contours++;
    }

    private void Turn(Vector2 before, Vector2 after)
    {
        var cross = before.X * after.Y - before.Y * after.X;
        if (cross * cross <= Straight * before.LengthSquared() * after.LengthSquared())
        {
            // Straight on is no turn; straight back is a contour that folds onto itself.
            if (Vector2.Dot(before, after) < 0)
                _mayOverlap = true;
            return;
        }

        var sign = MathF.Sign(cross);
        if (_turn == 0)
            _turn = sign;
        else if (sign != _turn)
            _mayOverlap = true;
    }

    private void Rise(float dy)
    {
        var sign = MathF.Sign(dy);
        if (sign == 0)
            return;
        if (_firstRise == 0)
            _firstRise = sign;
        else if (sign != _lastRise)
            _riseChanges++;
        _lastRise = sign;
    }

    // Whether two contours' bounds come within a pixel of each other.
    private readonly bool Near(int a, int b)
    {
        var (i, j) = (4 * a, 4 * b);
        return _boxes[i] <= _boxes[j + 2] + 1 && _boxes[j] <= _boxes[i + 2] + 1 && _boxes[i + 1] <= _boxes[j + 3] + 1 &&
               _boxes[j + 1] <= _boxes[i + 3] + 1;
    }
}
