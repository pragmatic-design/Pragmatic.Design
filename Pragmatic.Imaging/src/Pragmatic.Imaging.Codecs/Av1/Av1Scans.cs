using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The default scans of the square transforms, 4×4 to 32×32: positions in the horizontal-first layout
///     (<c>horizontal * n + vertical</c>), each anti-diagonal in turn, its direction alternating. rav1e's and the
///     specification's tables follow this rule at every square size (checked against rav1e 0.8.1's
///     <c>default_scan_4x4</c> to <c>default_scan_32x32</c>).
/// </summary>
internal static class Av1Scans
{
    private static readonly ushort[][] Orders = [ZigZag(4), ZigZag(8), ZigZag(16), ZigZag(32)];

    public static ReadOnlySpan<ushort> For(int n) => Orders[BitOperations.Log2((uint)n) - 2];

    private static ushort[] ZigZag(int n)
    {
        var order = new ushort[n * n];
        var next = 0;
        for (var diagonal = 0; diagonal < (2 * n) - 1; diagonal++)
        {
            var first = Math.Max(0, diagonal - n + 1);
            var last = Math.Min(diagonal, n - 1);
            for (var i = 0; i <= last - first; i++)
            {
                // An even anti-diagonal runs from its lowest horizontal frequency up, an odd one down.
                var horizontal = diagonal % 2 == 0 ? first + i : last - i;
                order[next++] = (ushort)((horizontal * n) + diagonal - horizontal);
            }
        }

        return order;
    }
}
