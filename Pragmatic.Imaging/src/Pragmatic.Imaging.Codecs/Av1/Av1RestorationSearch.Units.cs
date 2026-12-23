namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The work done unit by unit, on the runner's workers: a unit's candidates, the exact error of its self-guided
///     choice, and its restoration. Each reads its own windows and writes its own slots, so the units of a plane are
///     done at the same time; only the choice between them, which prices each unit against the one before, is in order.
/// </summary>
internal sealed partial class Av1RestorationSearch : IAv1ParallelJob
{
    private const int PhaseCandidates = 0;
    private const int PhaseMeasure = 1;
    private const int PhaseApply = 2;

    private int _phase;
    private int _plane;
    private PlaneView _view;

    void IAv1ParallelJob.Run(int worker, int unit)
    {
        var plane = _plane;
        var view = _view;
        var size = _sizes[plane];
        var cols = _cols[plane];
        var (top, bottom) = view.Restoration.UnitRows(size, unit / cols, _rows[plane]);
        var (left, width) = view.Restoration.UnitColumns(size, unit % cols, cols);
        if (_phase == PhaseApply)
        {
            var choice = Unit(plane, unit);
            if (choice[0] != Av1RestorationCoder.None)
            {
                view.Restoration.RestoreUnit(view.Recon, view.Stride, left, width, top, bottom, choice[0], choice[1..],
                    _applyWindows[worker], _applyScratch[worker]);
            }

            return;
        }

        var windows = _windows[worker];
        windows.Load(view.Restoration, left, width, top, bottom);
        if (_phase == PhaseMeasure)
        {
            var sgr = _sgrParameters.AsSpan(unit * SgrValues, SgrValues);
            _sgrError[unit] = _selfGuided[worker].Measure(windows, view.Source, view.Stride, sgr[0], sgr[1], sgr[2]);
            return;
        }

        _noneError[unit] = NoneError(windows, view);
        _selfGuided[worker].Candidates(windows, view.Source, view.Stride,
            _sgrSetErrors.AsSpan(unit * Av1SelfGuidedSearch.Sets, Av1SelfGuidedSearch.Sets),
            _sgrSetWeights.AsSpan(unit * 2 * Av1SelfGuidedSearch.Sets, 2 * Av1SelfGuidedSearch.Sets));
        var wiener = _wiener[worker];
        wiener.Search(windows, plane, view.Source, view.Stride);
        _wienerError[unit] = wiener.Error;
        wiener.Taps.CopyTo(_wienerTaps.AsSpan(unit * Av1RestorationCoder.WienerValues));
    }

    // Every unit of `plane` through phase `phase`.
    private void RunUnits(int phase, PlaneView view, int plane)
    {
        _phase = phase;
        _view = view;
        _plane = plane;
        _runner.Run(this, _cols[plane] * _rows[plane]);
        _view = default;
    }
}
