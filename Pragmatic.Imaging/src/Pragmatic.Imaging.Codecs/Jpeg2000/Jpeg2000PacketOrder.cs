namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The packets of a tile in the order its progressions give them (T.800 B.12): layer-resolution-component-position,
///     resolution-layer-component-position, resolution-position-component-layer, position-component-resolution-layer and
///     component-position-resolution-layer, each within the bounds of its POC progression, a packet an earlier one gave
///     left out.
/// </summary>
/// <remarks>
///     The position orders visit the reference grid in steps of the smallest precinct any resolution of any component maps
///     to, and give a precinct's packets at the position its top-left corner maps to, or at the tile's edge for a precinct
///     the edge cuts (B.12.1.3), as OpenJPEG does.
/// </remarks>
internal static class Jpeg2000PacketOrder
{
    public static IEnumerable<(int Layer, int Resolution, int Component, int Precinct)> Packets(Jpeg2000TileHeader header,
        Jpeg2000TileComponent[] components, (long X0, long Y0, long X1, long Y1) tile)
    {
        var given = header.Progressions.Length > 1 ? new HashSet<(int, int, int, int)>() : null;
        foreach (var change in header.Progressions)
        {
            var bounds = change with
            {
                LayerEnd = Math.Min(change.LayerEnd, header.Cod.Layers),
                ComponentEnd = Math.Min(change.ComponentEnd, components.Length),
            };
            foreach (var packet in Progression(bounds, components, tile))
            {
                if (given is null || given.Add(packet))
                    yield return packet;
            }
        }
    }

    private static IEnumerable<(int, int, int, int)> Progression(Jpeg2000ProgressionChange change, Jpeg2000TileComponent[] components,
        (long X0, long Y0, long X1, long Y1) tile)
    {
        switch (change.Order)
        {
            case Jpeg2000ProgressionChange.Lrcp:
                for (var l = 0; l < change.LayerEnd; l++)
                    for (var r = change.ResolutionStart; r < change.ResolutionEnd; r++)
                        for (var c = change.ComponentStart; c < change.ComponentEnd; c++)
                            foreach (var p in AllPrecincts(components[c], r))
                                yield return (l, r, c, p);
                break;
            case Jpeg2000ProgressionChange.Rlcp:
                for (var r = change.ResolutionStart; r < change.ResolutionEnd; r++)
                    for (var l = 0; l < change.LayerEnd; l++)
                        for (var c = change.ComponentStart; c < change.ComponentEnd; c++)
                            foreach (var p in AllPrecincts(components[c], r))
                                yield return (l, r, c, p);
                break;
            case Jpeg2000ProgressionChange.Rpcl:
            {
                var (dx, dy) = Step(components, 0, components.Length);
                for (var r = change.ResolutionStart; r < change.ResolutionEnd; r++)
                    for (var y = tile.Y0; y < tile.Y1; y += dy - y % dy)
                        for (var x = tile.X0; x < tile.X1; x += dx - x % dx)
                            for (var c = change.ComponentStart; c < change.ComponentEnd; c++)
                                if (PrecinctAt(components[c], r, x, y, tile) is { } p)
                                    for (var l = 0; l < change.LayerEnd; l++)
                                        yield return (l, r, c, p);
                break;
            }
            case Jpeg2000ProgressionChange.Pcrl:
            {
                var (dx, dy) = Step(components, 0, components.Length);
                for (var y = tile.Y0; y < tile.Y1; y += dy - y % dy)
                    for (var x = tile.X0; x < tile.X1; x += dx - x % dx)
                        for (var c = change.ComponentStart; c < change.ComponentEnd; c++)
                            for (var r = change.ResolutionStart; r < change.ResolutionEnd; r++)
                                if (PrecinctAt(components[c], r, x, y, tile) is { } p)
                                    for (var l = 0; l < change.LayerEnd; l++)
                                        yield return (l, r, c, p);
                break;
            }
            default:
                for (var c = change.ComponentStart; c < change.ComponentEnd; c++)
                {
                    var (dx, dy) = Step(components, c, c + 1);
                    for (var y = tile.Y0; y < tile.Y1; y += dy - y % dy)
                        for (var x = tile.X0; x < tile.X1; x += dx - x % dx)
                            for (var r = change.ResolutionStart; r < change.ResolutionEnd; r++)
                                if (PrecinctAt(components[c], r, x, y, tile) is { } p)
                                    for (var l = 0; l < change.LayerEnd; l++)
                                        yield return (l, r, c, p);
                }

                break;
        }
    }

    private static IEnumerable<int> AllPrecincts(Jpeg2000TileComponent component, int r)
    {
        if (r >= component.Resolutions.Length)
            yield break;
        var resolution = component.Resolutions[r];
        for (var p = 0; p < resolution.PrecinctsAcross * resolution.PrecinctsDown; p++)
            yield return p;
    }

    // The smallest step on the reference grid between two precincts of the components from first to end, at any resolution.
    private static (long Dx, long Dy) Step(Jpeg2000TileComponent[] components, int first, int end)
    {
        long dx = long.MaxValue, dy = long.MaxValue;
        for (var c = first; c < end; c++)
        {
            var component = components[c];
            var levels = component.Resolutions.Length - 1;
            for (var r = 0; r <= levels; r++)
            {
                var resolution = component.Resolutions[r];
                dx = Math.Min(dx, (long)component.Info.Dx << Math.Min(62, resolution.PrecinctWidthExponent + levels - r));
                dy = Math.Min(dy, (long)component.Info.Dy << Math.Min(62, resolution.PrecinctHeightExponent + levels - r));
            }
        }

        return (Math.Max(1, dx), Math.Max(1, dy));
    }

    // The precinct of resolution r whose packets come at (x, y) on the reference grid, or null for none (B.12.1.3).
    private static int? PrecinctAt(Jpeg2000TileComponent component, int r, long x, long y, (long X0, long Y0, long X1, long Y1) tile)
    {
        if (r >= component.Resolutions.Length)
            return null;
        var resolution = component.Resolutions[r];
        if (resolution.PrecinctsAcross == 0 || resolution.PrecinctsDown == 0)
            return null;
        var levelNo = component.Resolutions.Length - 1 - r;
        int rpx = resolution.PrecinctWidthExponent + levelNo, rpy = resolution.PrecinctHeightExponent + levelNo;
        if (rpx > 62 || rpy > 62)
            return null;
        long stepX = (long)component.Info.Dx << rpx, stepY = (long)component.Info.Dy << rpy;
        var onRow = y % stepY == 0 || (y == tile.Y0 && (resolution.Y0 << levelNo) % (1L << rpy) != 0);
        var onColumn = x % stepX == 0 || (x == tile.X0 && (resolution.X0 << levelNo) % (1L << rpx) != 0);
        if (!onRow || !onColumn)
            return null;

        long scaleX = (long)component.Info.Dx << levelNo, scaleY = (long)component.Info.Dy << levelNo;
        var i = (CeilDiv(x, scaleX) >> resolution.PrecinctWidthExponent) - (resolution.X0 >> resolution.PrecinctWidthExponent);
        var j = (CeilDiv(y, scaleY) >> resolution.PrecinctHeightExponent) - (resolution.Y0 >> resolution.PrecinctHeightExponent);
        if (i < 0 || j < 0 || i >= resolution.PrecinctsAcross || j >= resolution.PrecinctsDown)
            return null;
        return (int)(i + j * resolution.PrecinctsAcross);
    }

    private static long CeilDiv(long value, long divisor) => (value + divisor - 1) / divisor;
}
