namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The work done superblock by superblock, on the runner's workers: a superblock's error at every strength, then its
///     filtering at its preset. Each reads the deblocked copy and the source, and writes its own slots or its own samples.
/// </summary>
internal sealed partial class Av1CdefSearch
{
    private const int PhaseMeasure = 0;
    private const int PhaseApply = 1;
    private const int PhaseSearch = 2;

    private readonly int[] _lumaBestPair = new int[Strengths];
    private readonly long[] _lumaBestError = new long[Strengths];
    private int _phase;
    private Av1Frame? _frame;
    private Av1Planes? _deblocked;
    private int _searchSuperblocks;
    private bool _searchChroma;

    // An item is a superblock, or in a preset search a luma strength (Av1CdefSearch.Presets.cs).
    void IAv1ParallelJob.Run(int worker, int sb)
    {
        if (_phase == PhaseSearch)
        {
            SearchLuma(sb);
            return;
        }

        var frame = _frame!;
        var deblocked = _deblocked!;
        var scratch = _scratches[worker];
        var chroma = !frame.Source.Monochrome;
        if (_phase == PhaseMeasure)
        {
            var count = Blocks(scratch, frame, sb);
            _choice[sb] = count == 0 ? -1 : 0;
            if (count == 0 || !Enabled)
                return;
            MeasureLuma(scratch, frame, deblocked, sb, count);
            if (!chroma)
                return;
            MeasureChroma(scratch, frame, deblocked, sb, count, 1);
            MeasureChroma(scratch, frame, deblocked, sb, count, 2);
            return;
        }

        if (_choice[sb] < 0)
            return;
        var blocks = Blocks(scratch, frame, sb);
        Apply(scratch, frame, deblocked, sb, blocks, 0, _lumaStrengths[_choice[sb]]);
        if (!chroma)
            return;
        Apply(scratch, frame, deblocked, sb, blocks, 1, _chromaStrengths[_choice[sb]]);
        Apply(scratch, frame, deblocked, sb, blocks, 2, _chromaStrengths[_choice[sb]]);
    }

    // Every superblock of the frame through phase `phase`.
    private void RunSuperblocks(int phase, Av1Frame frame, Av1Planes deblocked, int superblocks)
    {
        _phase = phase;
        _frame = frame;
        _deblocked = deblocked;
        _runner.Run(this, superblocks);
        _frame = null;
        _deblocked = null;
    }
}
