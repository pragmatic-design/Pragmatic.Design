using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The 8-bit matrix/TRC conversion to sRGB, prepared once: each input level's curve value already multiplied into the
///     matrix column it meets, so a pixel is three 16-byte loads, three adds, a clamp, a multiply-add, a truncation and three
///     lookups in sRGB's output table, with no branch that depends on the colour (#1053).
/// </summary>
/// <remarks>
///     The bytes are those of the scalar formula, <c>output[(int)(Clamp(m0·r + m1·g + m2·b + offset, 0, 1) · 65535 + 0.5)]</c>,
///     because each lane is that formula in the same order: the products are the same single-precision products, summed
///     red, green, blue, then the offset; the clamp, the scale and the half are the same operations; truncation of a value in
///     [0.5, 65535.5] is the same in both. The index is masked to the table, which changes no index in range and maps the
///     NaN a malformed curve could give to entry 0, where the scalar cast puts it too.
/// </remarks>
internal readonly struct SrgbMatrixTransform8
{
    private const int OutputSteps = 65536;

    /// <summary>The length of the tables: red's 256 entries, then green's, then blue's.</summary>
    public const int TableLength = 3 * 256;

    private readonly Vector128<float>[] _tables;
    private readonly Vector128<float> _offset;
    private readonly byte[] _output;

    private SrgbMatrixTransform8(Vector128<float>[] tables, Vector128<float> offset, byte[] output)
    {
        _tables = tables;
        _offset = offset;
        _output = output;
    }

    /// <summary>
    ///     The transform for these input tables (256 levels each), row-major matrix, offset and output table, written into
    ///     <paramref name="tables" />, of at least <see cref="TableLength" /> entries, which the transform reads from then on.
    /// </summary>
    public static SrgbMatrixTransform8 Create<TShift>(Vector128<float>[] tables, float[][] input, float[] m, TShift shift, byte[] output)
        where TShift : struct, IPcsShift
    {
        if (tables.Length < TableLength)
            throw new ArgumentException($"The tables need {TableLength} entries.", nameof(tables));
        if (output.Length != OutputSteps)
            throw new ArgumentException($"The output table has {OutputSteps} entries, the range the index is masked to.", nameof(output));
        for (var v = 0; v < 256; v++)
        {
            var (r, g, b) = (input[0][v], input[1][v], input[2][v]);
            tables[v] = Vector128.Create(m[0] * r, m[3] * r, m[6] * r, 0f);
            tables[256 + v] = Vector128.Create(m[1] * g, m[4] * g, m[7] * g, 0f);
            tables[512 + v] = Vector128.Create(m[2] * b, m[5] * b, m[8] * b, 0f);
        }

        // The shift of zero is the offset itself: 0 + offset is exact.
        return new SrgbMatrixTransform8(tables, Vector128.Create(shift.Red(0f), shift.Green(0f), shift.Blue(0f), 0f), output);
    }

    /// <summary>Tables for <see cref="Create{TShift}" /> from the shared pool: give them back with <see cref="Return" />.</summary>
    public static Vector128<float>[] RentTables() => ArrayPool<Vector128<float>>.Shared.Rent(TableLength);

    public static void Return(Vector128<float>[] tables) => ArrayPool<Vector128<float>>.Shared.Return(tables);

    /// <summary>Converts the red, green and blue of every pixel of <paramref name="row" /> in place, leaving any other channel.</summary>
    public void Apply(Span<byte> row, int channels)
    {
        ref var red = ref MemoryMarshal.GetArrayDataReference(_tables);
        ref var green = ref Unsafe.Add(ref red, 256);
        ref var blue = ref Unsafe.Add(ref red, 512);
        ref var output = ref MemoryMarshal.GetArrayDataReference(_output);
        var offset = _offset;
        var one = Vector128<float>.One;
        var scale = Vector128.Create((float)(OutputSteps - 1));
        var half = Vector128.Create(0.5f);
        var mask = Vector128.Create(OutputSteps - 1);

        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            // Byte-indexed into 256 entries each, and the output index masked to its 65,536: always in range.
            var sum = Unsafe.Add(ref red, row[i]) + Unsafe.Add(ref green, row[i + 1]) + Unsafe.Add(ref blue, row[i + 2]) + offset;
            var clamped = Vector128.MinNative(Vector128.MaxNative(sum, Vector128<float>.Zero), one);
            var index = Vector128.ConvertToInt32Native(clamped * scale + half) & mask;
            row[i] = Unsafe.Add(ref output, index.GetElement(0));
            row[i + 1] = Unsafe.Add(ref output, index.GetElement(1));
            row[i + 2] = Unsafe.Add(ref output, index.GetElement(2));
        }
    }
}
