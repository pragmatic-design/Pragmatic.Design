// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The presets of a frame from each superblock's error at every strength: libaom's greedy selection
///     (<c>joint_strength_search_dual</c>), one pair of a luma and a chroma strength added at a time, then each replaced
///     once by the best given the others.
/// </summary>
internal sealed partial class Av1CdefSearch
{
    // The presets: for each count of them, the best found one at a time, then each replaced once by the best given the
    // others; the count whose error and bits cost least wins.
    private void Choose(int superblocks, int coded, bool chroma, double lambda)
    {
        var presetBits = chroma ? 12 : 6;
        var bestCost = double.MaxValue;
        for (var bits = 0; bits <= 3; bits++)
        {
            var presets = 1 << bits;
            _cheapest.AsSpan(0, superblocks).Fill(long.MaxValue);
            for (var p = 0; p < presets; p++)
                _set[p] = BestAddition(superblocks, chroma);
            for (var p = 0; p < presets; p++)
                _set[p] = BestReplacement(superblocks, chroma, presets, p);

            var error = Total(superblocks, presets);
            var cost = error + (lambda * ((bits * coded) + (presets * presetBits)));
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            Bits = bits;
            _set.AsSpan(0, presets).CopyTo(_bestSet);
        }

        var count = 1 << Bits;
        for (var p = 0; p < count; p++)
        {
            _lumaStrengths[p] = StrengthOf(_bestSet[p] / Strengths);
            _chromaStrengths[p] = chroma ? StrengthOf(_bestSet[p] % Strengths) : (byte)0;
        }

        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] < 0)
                continue;
            var best = long.MaxValue;
            for (var p = 0; p < count; p++)
            {
                var error = PairError(sb, _bestSet[p]);
                if (error >= best)
                    continue;
                best = error;
                _choice[sb] = p;
            }
        }
    }

    // The pair that lowers the frame's error most when added as a preset, the superblocks' cheapest so far updated with it.
    private int BestAddition(int superblocks, bool chroma)
    {
        var best = Search(superblocks, chroma);
        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] >= 0)
                _cheapest[sb] = Math.Min(_cheapest[sb], PairError(sb, best));
        }

        return best;
    }

    // The pair that, in place of preset p and with the others kept, leaves the frame's error least.
    private int BestReplacement(int superblocks, bool chroma, int presets, int p)
    {
        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] < 0)
                continue;
            var cheapest = long.MaxValue;
            for (var q = 0; q < presets; q++)
            {
                if (q != p)
                    cheapest = Math.Min(cheapest, PairError(sb, _set[q]));
            }

            _cheapest[sb] = cheapest;
        }

        var best = Search(superblocks, chroma);
        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] >= 0)
                _cheapest[sb] = Math.Min(_cheapest[sb], PairError(sb, best));
        }

        return best;
    }

    // Over every pair, the one whose error, each superblock taking it or its cheapest of the others, sums least; of equal
    // ones the first, luma strength first. Each luma strength's best is found on a worker of the runner, its chroma
    // strengths in order, and the least of those, the lowest luma of equal ones, is the pair a search of all in order finds.
    private int Search(int superblocks, bool chroma)
    {
        _searchSuperblocks = superblocks;
        _searchChroma = chroma;
        _phase = PhaseSearch;
        _runner.Run(this, Strengths);
        var best = 0;
        var bestError = long.MaxValue;
        for (var luma = 0; luma < Strengths; luma++)
        {
            if (_lumaBestError[luma] >= bestError)
                continue;
            bestError = _lumaBestError[luma];
            best = _lumaBestPair[luma];
        }

        return best;
    }

    // The best pair of one luma strength, into _lumaBestPair and _lumaBestError.
    private void SearchLuma(int luma)
    {
        var superblocks = _searchSuperblocks;
        var best = luma * Strengths;
        var bestError = long.MaxValue;
        var chromaStrengths = _searchChroma ? Strengths : 1;
        for (var c = 0; c < chromaStrengths; c++)
        {
            var pair = (luma * Strengths) + c;
            long error = 0;
            for (var sb = 0; sb < superblocks && error < bestError; sb++)
            {
                if (_choice[sb] < 0)
                    continue;
                var here = PairError(sb, pair);
                error += Math.Min(here, _cheapest[sb]);
            }

            if (error >= bestError)
                continue;
            bestError = error;
            best = pair;
        }

        _lumaBestPair[luma] = best;
        _lumaBestError[luma] = bestError;
    }

    private long Total(int superblocks, int presets)
    {
        long total = 0;
        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] < 0)
                continue;
            var cheapest = long.MaxValue;
            for (var p = 0; p < presets; p++)
                cheapest = Math.Min(cheapest, PairError(sb, _set[p]));
            total += cheapest;
        }

        return total;
    }

    private long PairError(int sb, int pair) =>
        _lumaError[(sb * Strengths) + (pair / Strengths)] + _chromaError[(sb * Strengths) + (pair % Strengths)];
}
