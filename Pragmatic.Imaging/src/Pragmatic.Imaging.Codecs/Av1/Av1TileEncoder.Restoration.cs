// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The loop restoration units a superblock codes, the inverse of the decoder's <c>loop_restoration_read_sb_coeffs</c>:
///     each unit whose top-left corner lies in the superblock, its type under the plane's lr_type, then its coefficients
///     against the last ones of its plane in the tile.
/// </summary>
internal sealed partial class Av1TileEncoder
{
    // Each plane's references, reset at the start of the tile: six Wiener taps and two self-guided weights apiece.
    private readonly int[] _wienerReference = new int[3 * Av1RestorationCoder.WienerValues];
    private readonly int[] _sgrReference = new int[3 * Av1RestorationCoder.SelfGuidedValues];

    // av1_loop_restoration_corners_in_sb for a 64×64 superblock at 4×4 row r and column c, without superres.
    private void WriteRestoration(Av1RestorationSearch restoration, int r, int c)
    {
        var planes = _monochrome ? 1 : 3;
        for (var plane = 0; plane < planes; plane++)
        {
            var type = restoration.Type(plane);
            if (type == Av1RestorationSearch.FrameNone)
                continue;
            var sub = plane == 0 ? 0 : 1;
            var size = restoration.UnitSize(plane);
            var cols = restoration.UnitCols(plane);
            var rows = restoration.UnitRows(plane);
            var perMi = 4 >> sub;
            var col0 = ((c * perMi) + size - 1) / size;
            var row0 = ((r * perMi) + size - 1) / size;
            var col1 = Math.Min((((c + 16) * perMi) + size - 1) / size, cols);
            var row1 = Math.Min((((r + 16) * perMi) + size - 1) / size, rows);
            for (var row = row0; row < row1; row++)
            {
                for (var col = col0; col < col1; col++)
                    WriteUnit(plane, type, restoration.Unit(plane, (row * cols) + col));
            }
        }
    }

    // One unit: its type as the plane's lr_type codes it, then the coefficients of its filter.
    private void WriteUnit(int plane, int frameType, ReadOnlySpan<int> unit)
    {
        var type = unit[0];
        switch (frameType)
        {
            case Av1RestorationSearch.FrameSwitchable:
                _writer.Symbol(type, _cdfs.SwitchableRestore());
                break;
            case Av1RestorationSearch.FrameWiener:
                _writer.Symbol(type == Av1RestorationCoder.Wiener ? 1 : 0, _cdfs.WienerRestore());
                break;
            default:
                _writer.Symbol(type == Av1RestorationCoder.SelfGuided ? 1 : 0, _cdfs.SgrprojRestore());
                break;
        }

        if (type == Av1RestorationCoder.Wiener)
        {
            Av1RestorationCoder.WriteWiener(_writer, plane, unit[1..],
                _wienerReference.AsSpan(plane * Av1RestorationCoder.WienerValues, Av1RestorationCoder.WienerValues));
        }
        else if (type == Av1RestorationCoder.SelfGuided)
        {
            Av1RestorationCoder.WriteSelfGuided(_writer, unit[1], unit[2], unit[3],
                _sgrReference.AsSpan(plane * Av1RestorationCoder.SelfGuidedValues, Av1RestorationCoder.SelfGuidedValues));
        }
    }
}
