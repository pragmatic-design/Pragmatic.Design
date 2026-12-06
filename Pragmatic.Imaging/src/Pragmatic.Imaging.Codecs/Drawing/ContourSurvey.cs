using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The rows where a path can overlap itself, judged from its lines in the order they come: a contour that is simple
///     cannot overlap itself, and two contours further apart than a pixel cannot overlap each other. Only the rows where one
///     of those fails need <see cref="OverlapCoverage" />, and the rasterizer searches those alone (#1098).
/// </summary>
/// <remarks>
///     <para>
///         A contour starts where a line does not start at the end of the one before. It is simple when it is convex: it
///         turns one way only and its direction goes up and down once each, which rules out a star, turning one way but
///         winding twice. Or when it goes up and down once each, or left and right once each: then it is two chains, each
///         going one way, from its lowest point to its highest, and simple when they do not change sides, which one walk
///         down both finds. Or when whoever traced it says so (<see cref="DeclareSimple" />), as the stroker does for a
///         band it can vouch for.
///     </para>
///     <para>
///         A contour not found simple, or left open, puts the rows of its bounds to the search; two simple ones whose bounds
///         come within a pixel of each other put the rows where both reach. The search decides there, as it would without
///         the survey.
///     </para>
/// </remarks>
internal struct ContourSurvey
{
    // Below this, a turn is a straight continuation: the lines of a flattened curve meet at angles this small.
    private const float Straight = 1e-6f;

    // Past this many simple contours the pairs of bounds are not compared, and every row is searched: the comparison goes
    // as the square.
    private const int ManyContours = 256;

    // A row number past what a float in an image can mean: the bounds of a line far outside are cut to it.
    private const float FarRow = 1 << 30;

    private float[]? _boxes;
    private int[]? _rows;
    private Vector2[]? _points;
    private int _contours;
    private int _rowCount;
    private int _pointCount;
    private bool _everyRow;
    private bool _settled;
    private bool _simpleNext;

    private bool _open;
    private bool _declared;
    private bool _turnsBoth;
    private bool _folds;
    private Vector2 _start;
    private Vector2 _end;
    private Vector2 _firstDirection;
    private Vector2 _lastDirection;
    private float _turn;
    private float _firstRise;
    private float _lastRise;
    private int _riseChanges;
    private float _firstRun;
    private float _lastRun;
    private int _runChanges;
    private Vector2 _min;
    private Vector2 _max;

    /// <summary>Forgets the lines added so far, keeping its arrays for the next path.</summary>
    public void Reset() => this = new ContourSurvey { _boxes = _boxes, _rows = _rows, _points = _points };

    /// <summary>The next contour is simple: whoever traces it knows, where the survey could not tell.</summary>
    public void DeclareSimple() => _simpleNext = true;

    public void Add(Vector2 from, Vector2 to)
    {
        if (!_open || from != _end)
        {
            Close();
            (_open, _start, _min, _max, _pointCount) = (true, from, from, from, 0);
            (_declared, _simpleNext) = (_simpleNext, false);
            (_turnsBoth, _folds) = (false, false);
            (_firstDirection, _lastDirection, _turn) = (default, default, 0);
            (_firstRise, _lastRise, _riseChanges, _firstRun, _lastRun, _runChanges) = (0, 0, 0, 0, 0, 0);
            Push(from);
        }

        // A declaration holds for the contour the next line starts, and none other.
        _simpleNext = false;
        _end = to;
        (_min, _max) = (Vector2.Min(_min, to), Vector2.Max(_max, to));
        var direction = to - from;
        if (direction == Vector2.Zero)
            return;
        Push(to);
        if (_firstDirection == Vector2.Zero)
            _firstDirection = direction;
        else
            Turn(_lastDirection, direction);
        _lastDirection = direction;
        Change(direction.Y, ref _firstRise, ref _lastRise, ref _riseChanges);
        Change(direction.X, ref _firstRun, ref _lastRun, ref _runChanges);
    }

    /// <summary>
    ///     The rows that two parts of the lines added so far can share a pixel in, as runs from a first row to the row after
    ///     the last, in order and apart; or every row, when <paramref name="everyRow" /> says so.
    /// </summary>
    public ReadOnlySpan<int> RowsToSearch(out bool everyRow)
    {
        if (!_settled)
            Settle();
        everyRow = _everyRow;
        return _everyRow ? [] : _rows.AsSpan(0, _rowCount);
    }

    private void Settle()
    {
        Close();
        _settled = true;
        if (_contours > ManyContours)
        {
            _everyRow = true;
            return;
        }

        ReadOnlySpan<float> boxes = _boxes;
        for (var i = 0; i < _contours; i++)
        {
            for (var j = i + 1; j < _contours; j++)
            {
                var (a, b) = (4 * i, 4 * j);
                if (boxes[a] <= boxes[b + 2] + 1 && boxes[b] <= boxes[a + 2] + 1 && boxes[a + 1] <= boxes[b + 3] + 1 &&
                    boxes[b + 1] <= boxes[a + 3] + 1)
                    Mark(MathF.Max(boxes[a + 1], boxes[b + 1]) - 1, MathF.Min(boxes[a + 3], boxes[b + 3]) + 1);
            }
        }

        Merge();
    }

    private void Close()
    {
        if (!_open)
            return;
        _open = false;
        if (!Simple())
        {
            Mark(_min.Y, _max.Y);
            return;
        }

        _boxes ??= new float[16];
        if (4 * (_contours + 1) > _boxes.Length)
            Array.Resize(ref _boxes, _boxes.Length * 2);
        (_boxes[4 * _contours], _boxes[4 * _contours + 1], _boxes[4 * _contours + 2], _boxes[4 * _contours + 3]) =
            (_min.X, _min.Y, _max.X, _max.Y);
        _contours++;
    }

    private bool Simple()
    {
        if (_end != _start || _firstDirection == Vector2.Zero)
            return false;
        if (_declared)
            return true;

        Turn(_lastDirection, _firstDirection);
        Change(_firstRise, ref _firstRise, ref _lastRise, ref _riseChanges);
        Change(_firstRun, ref _firstRun, ref _lastRun, ref _runChanges);
        if (_folds)
            return false;
        if (!_turnsBoth && _riseChanges <= 2)
            return true;

        // The closing point repeats the first.
        var points = _points.AsSpan(0, _pointCount - 1);
        return (_riseChanges == 2 && Monotone(points, false)) || (_runChanges == 2 && Monotone(points, true));
    }

    private void Turn(Vector2 before, Vector2 after)
    {
        var cross = before.X * after.Y - before.Y * after.X;
        if (cross * cross <= Straight * before.LengthSquared() * after.LengthSquared())
        {
            // Straight on is no turn; straight back is a contour that folds onto itself.
            if (Vector2.Dot(before, after) < 0)
                _folds = true;
            return;
        }

        var sign = MathF.Sign(cross);
        if (_turn == 0)
            _turn = sign;
        else if (sign != _turn)
            _turnsBoth = true;
    }

    // Counts the changes of sign of a direction's component, from the first, ignoring the steps that keep it at 0.
    private static void Change(float component, ref float first, ref float last, ref int changes)
    {
        var sign = MathF.Sign(component);
        if (sign == 0)
            return;
        if (first == 0)
            first = sign;
        else if (sign != last)
            changes++;
        last = sign;
    }

    // Whether a closed contour that goes one way and back once along an axis, y or (swapped) x, is simple: its two chains
    // from the lowest point to the highest never change sides. Walked down both at once, the two are compared at every
    // height a point of either stands at; between two such heights each is one straight line, so a change of sides shows
    // at one of them. A chain flat at a height between its ends is not judged, nor are two that meet there.
    private static bool Monotone(ReadOnlySpan<Vector2> points, bool swapped)
    {
        var n = points.Length;
        if (n < 3)
            return false;
        var (top, bottom) = (0, 0);
        for (var i = 1; i < n; i++)
        {
            if (V(points[i], swapped) < V(points[top], swapped))
                top = i;
            if (V(points[i], swapped) > V(points[bottom], swapped))
                bottom = i;
        }

        var (vTop, vBottom) = (V(points[top], swapped), V(points[bottom], swapped));
        if (!(vBottom > vTop))
            return false;

        // Each chain starts from its last point at the top's height, forward from the top for one, back for the other.
        var a = top;
        while (V(points[(a + 1) % n], swapped) == vTop && (a + 1) % n != bottom)
            a = (a + 1) % n;
        var b = top;
        while (V(points[(b + n - 1) % n], swapped) == vTop && (b + n - 1) % n != bottom)
            b = (b + n - 1) % n;

        var side = MathF.Sign(U(points[a], swapped) - U(points[b], swapped));
        while (true)
        {
            var (nextA, nextB) = ((a + 1) % n, (b + n - 1) % n);
            var (vA, vB) = (V(points[nextA], swapped), V(points[nextB], swapped));
            if (vA < V(points[a], swapped) || vB < V(points[b], swapped))
                return false;
            var v = MathF.Min(vA, vB);
            if (v >= vBottom)
                break;
            if (V(points[a], swapped) == v || V(points[b], swapped) == v)
                return false;

            var difference = Along(points[a], points[nextA], v, swapped) - Along(points[b], points[nextB], v, swapped);
            var sign = MathF.Sign(difference);
            if (sign == 0 || (side != 0 && sign != side))
                return false;
            side = sign;
            if (vA == v)
                a = nextA;
            if (vB == v)
                b = nextB;
        }

        // Both chains are one line from here to the bottom's height: they end on the same sides they kept, or meet.
        var end = MathF.Sign(U(points[(a + 1) % n], swapped) - U(points[(b + n - 1) % n], swapped));
        return side != 0 && (end == 0 || end == side);
    }

    private static float V(Vector2 point, bool swapped) => swapped ? point.X : point.Y;

    private static float U(Vector2 point, bool swapped) => swapped ? point.Y : point.X;

    // Where the line from p to q is at height v, which lies between theirs.
    private static float Along(Vector2 p, Vector2 q, float v, bool swapped)
    {
        var (vp, vq) = (V(p, swapped), V(q, swapped));
        var (up, uq) = (U(p, swapped), U(q, swapped));
        return up + (uq - up) * ((v - vp) / (vq - vp));
    }

    private void Push(Vector2 point)
    {
        _points ??= new Vector2[64];
        if (_pointCount == _points.Length)
            Array.Resize(ref _points, 2 * _points.Length);
        _points[_pointCount++] = point;
    }

    // The rows from the one top falls in to the one bottom falls in, to be searched.
    private void Mark(float top, float bottom)
    {
        _rows ??= new int[16];
        if (_rowCount + 2 > _rows.Length)
            Array.Resize(ref _rows, 2 * _rows.Length);
        _rows[_rowCount++] = (int)MathF.Floor(Math.Clamp(top, -FarRow, FarRow));
        _rows[_rowCount++] = (int)MathF.Floor(Math.Clamp(bottom, -FarRow, FarRow)) + 1;
    }

    // The runs in order of their first rows, those that touch or overlap made one.
    private void Merge()
    {
        if (_rowCount <= 2)
            return;
        var runs = _rows.AsSpan(0, _rowCount);
        for (var i = 2; i < runs.Length; i += 2)
        {
            var (first, last) = (runs[i], runs[i + 1]);
            var j = i - 2;
            for (; j >= 0 && runs[j] > first; j -= 2)
                (runs[j + 2], runs[j + 3]) = (runs[j], runs[j + 1]);
            (runs[j + 2], runs[j + 3]) = (first, last);
        }

        var kept = 2;
        for (var i = 2; i < runs.Length; i += 2)
        {
            if (runs[i] <= runs[kept - 1])
            {
                runs[kept - 1] = Math.Max(runs[kept - 1], runs[i + 1]);
                continue;
            }

            (runs[kept], runs[kept + 1]) = (runs[i], runs[i + 1]);
            kept += 2;
        }

        _rowCount = kept;
    }
}
