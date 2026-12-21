// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // The segment the n-square at (r, c) is quantized in, its steps set for Residual.
    private int UseSegment(int r, int c, int n)
    {
        var segment = _segmentation.SegmentOf(Unit(r, c), n >> 3);
        _dcStep = _segmentation.DcStep(segment);
        _acStep = _segmentation.AcStep(segment);
        return segment;
    }

    // intra_segment_id() after skip: nothing when the frame has no segments; for a skipped block, no symbol and the
    // predicted segment, which is the one a decoder records; otherwise the segment, coded against the prediction. Returns
    // the segment the block is recorded with.
    private int WriteSegment<TSink>(ref TSink sink, int r, int c, bool skip, int segment)
        where TSink : IAv1SymbolSink
    {
        if (!_segmentation.Enabled)
            return 0;
        var (prediction, context) = SegmentPrediction(r, c);
        if (skip)
            return prediction;
        sink.Symbol(NegInterleave(segment, prediction, _segmentation.Count), _cdfs.SegmentId(context));
        return segment;
    }

    // get_segment_pred(): the segment above if the one above left agrees with it, else the one to the left, either alone
    // where only it is inside the tile; the context counts how far the three agree.
    private (int Prediction, int Context) SegmentPrediction(int r, int c)
    {
        var unit = Unit(r, c);
        var upLeft = HasAbove(r) && HasLeft(c) ? _segments[unit - _blockCols - 1] : -1;
        var up = HasAbove(r) ? _segments[unit - _blockCols] : -1;
        var left = HasLeft(c) ? _segments[unit - 1] : -1;
        var context = upLeft < 0 || up < 0 || left < 0 ? 0
            : upLeft == up && upLeft == left ? 2
            : upLeft == up || upLeft == left || up == left ? 1
            : 0;
        var prediction = up < 0 ? Math.Max(left, 0)
            : left < 0 ? up
            : upLeft == up ? up
            : left;
        return (Math.Min(prediction, _segmentation.Count - 1), context);
    }

    // neg_interleave(): the segment's distance from the prediction folded into 0, 1, 2… alternately above and below it,
    // within the segments in use.
    private static int NegInterleave(int x, int reference, int max)
    {
        if (reference == 0)
            return x;
        if (reference >= max - 1)
            return -x + max - 1;
        var diff = x - reference;
        if (2 * reference < max)
        {
            if (Math.Abs(diff) <= reference)
                return diff > 0 ? (diff << 1) - 1 : (-diff) << 1;
            return x;
        }

        if (Math.Abs(diff) < max - reference)
            return diff > 0 ? (diff << 1) - 1 : (-diff) << 1;
        return max - x - 1;
    }
}
