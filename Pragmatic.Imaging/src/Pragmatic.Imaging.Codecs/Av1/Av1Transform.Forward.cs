using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Av1;

internal static partial class Av1Transform
{
    // The amplitude of the impulses the inverse is measured with: large enough that its rounding is lost in the
    // fraction, small enough that no stage clamps.
    private const int Impulse = 1 << 13;

    // Per kind (DCT, ADST, identity) and log2 of the size less two, the forward one-dimensional transform, transposed:
    // the inverse of the inverse's matrix, its row k (coefficient k) stored down column k. The ADST stops at 16.
    // Single precision is enough: the coefficients only choose levels, and the reconstruction comes from the levels
    // through the integer inverse.
    private static readonly float[]?[][] ForwardMatrices = BuildForwardMatrices();

    /// <summary>
    ///     The forward transform of the <paramref name="n" />-square <paramref name="residual" /> under
    ///     <paramref name="txType" />, at the scale of the coefficients the inverse takes: rows, then columns, each the
    ///     inverse of the one-dimensional inverse the decoder runs, with the gain of its shifts taken out. Coefficients are
    ///     stored horizontal-frequency first, as the scans read them.
    /// </summary>
    // Every sample of the three buffers is written before it is read: zeroing them first is a third of the transform.
    [SkipLocalsInit]
    public static void Forward(ReadOnlySpan<int> residual, int n, int txType, Span<double> coefficients)
    {
        var log2 = BitOperations.Log2((uint)n) - 2;
        var vertical = ForwardMatrix(VerticalKind(txType), n);
        var horizontal = ForwardMatrix(HorizontalKind(txType), n);
        var area = n * n;
        Span<float> samples = stackalloc float[area];
        Span<float> rows = stackalloc float[area];
        Span<float> columns = stackalloc float[area];
        for (var i = 0; i < area; i++)
            samples[i] = residual[i];

        // rows[y, h]: each row of samples through the horizontal transform; then the same down each column.
        Multiply(samples, horizontal, n, rows);
        var gain = (float)(1 << (IntermediateShift[log2] + 4));
        if (n == 4)
        {
            for (var y = 0; y < n; y++)
            {
                for (var h = 0; h < n; h++)
                    columns[(h * n) + y] = rows[(y * n) + h];
            }

            Multiply(columns, vertical, n, rows);
            for (var i = 0; i < area; i++)
                coefficients[i] = gain * rows[i];
            return;
        }

        // columns[k, h], down the columns without transposing them first: the same products summed in the same order,
        // turned to the horizontal-first layout as they are scaled.
        MultiplyDown(rows, vertical, n, columns);
        for (var h = 0; h < n; h++)
        {
            for (var k = 0; k < n; k++)
                coefficients[(h * n) + k] = gain * columns[(k * n) + h];
        }
    }

    // output[k, h] = Σ_y transform[k, y] · input[y, h], y in order from zero: what Multiply gives for output[h, k] from
    // the transposed input, each lane the same product, n of 8 to 32 lanes at a time.
    private static void MultiplyDown(ReadOnlySpan<float> input, float[] transposed, int n, Span<float> output)
    {
        ref var matrix = ref MemoryMarshal.GetArrayDataReference(transposed);
        ref var from = ref MemoryMarshal.GetReference(input);
        for (var k = 0; k < n; k++)
        {
            var sum0 = Vector256<float>.Zero;
            var sum1 = Vector256<float>.Zero;
            var sum2 = Vector256<float>.Zero;
            var sum3 = Vector256<float>.Zero;
            for (var y = 0; y < n; y++)
            {
                var weight = Vector256.Create(Unsafe.Add(ref matrix, (y * n) + k));
                var at = (nuint)(y * n);
                sum0 += Vector256.LoadUnsafe(ref from, at) * weight;
                if (n == 8)
                    continue;
                sum1 += Vector256.LoadUnsafe(ref from, at + 8) * weight;
                if (n == 16)
                    continue;
                sum2 += Vector256.LoadUnsafe(ref from, at + 16) * weight;
                sum3 += Vector256.LoadUnsafe(ref from, at + 24) * weight;
            }

            var target = output.Slice(k * n, n);
            sum0.CopyTo(target);
            if (n == 8)
                continue;
            sum1.CopyTo(target[8..]);
            if (n == 16)
                continue;
            sum2.CopyTo(target[16..]);
            sum3.CopyTo(target[24..]);
        }
    }

    // output[i, k] = Σ_j input[i, j] · transform[k, j], where transposed holds transform[k, j] at j·n + k: each output row a
    // sum of the transposed rows, weighted by the input row, n lanes at a time.
    private static void Multiply(ReadOnlySpan<float> input, float[] transposed, int n, Span<float> output)
    {
        for (var i = 0; i < n; i++)
        {
            var line = input.Slice(i * n, n);
            var target = output.Slice(i * n, n);
            if (n == 4)
            {
                var sum = Vector128<float>.Zero;
                for (var j = 0; j < 4; j++)
                    sum += Vector128.Create(transposed.AsSpan(j * 4, 4)) * line[j];
                sum.CopyTo(target);
                continue;
            }

            // The row's n outputs at once, up to 32 in four vectors, each lane summed over j in order from zero as one
            // vector at a time would sum it: the same floats, with each input broadcast once instead of once per vector.
            ref var matrix = ref MemoryMarshal.GetArrayDataReference(transposed);
            var sum0 = Vector256<float>.Zero;
            var sum1 = Vector256<float>.Zero;
            var sum2 = Vector256<float>.Zero;
            var sum3 = Vector256<float>.Zero;
            for (var j = 0; j < n; j++)
            {
                var weight = Vector256.Create(line[j]);
                var at = (nuint)(j * n);
                sum0 += Vector256.LoadUnsafe(ref matrix, at) * weight;
                if (n == 8)
                    continue;
                sum1 += Vector256.LoadUnsafe(ref matrix, at + 8) * weight;
                if (n == 16)
                    continue;
                sum2 += Vector256.LoadUnsafe(ref matrix, at + 16) * weight;
                sum3 += Vector256.LoadUnsafe(ref matrix, at + 24) * weight;
            }

            sum0.CopyTo(target);
            if (n == 8)
                continue;
            sum1.CopyTo(target[8..]);
            if (n == 16)
                continue;
            sum2.CopyTo(target[16..]);
            sum3.CopyTo(target[24..]);
        }
    }

    private static float[] ForwardMatrix(int kind, int n) => ForwardMatrices[kind][BitOperations.Log2((uint)n) - 2]!;

    private static float[]?[][] BuildForwardMatrices()
    {
        var matrices = new float[]?[3][];
        for (var kind = 0; kind < 3; kind++)
        {
            matrices[kind] = new float[4][];
            for (var log2 = 0; log2 < 4; log2++)
            {
                var n = 4 << log2;
                if (kind == Adst && n == 32)
                    continue;
                var inverse = Invert(InverseMatrix(kind, n), n);
                var transposed = new float[n * n];
                for (var k = 0; k < n; k++)
                {
                    for (var j = 0; j < n; j++)
                        transposed[(j * n) + k] = (float)inverse[(k * n) + j];
                }

                matrices[kind][log2] = transposed;
            }
        }

        return matrices;
    }

    // The one-dimensional inverse as a matrix, column j its response to an impulse in coefficient j.
    private static double[] InverseMatrix(int kind, int n)
    {
        var matrix = new double[n * n];
        var input = new int[MostSamples];
        var output = new int[MostSamples];
        for (var j = 0; j < n; j++)
        {
            Array.Clear(input);
            input[j] = Impulse;
            Inverse(kind, input, output, n);
            for (var i = 0; i < n; i++)
                matrix[(i * n) + j] = output[i] / (double)Impulse;
        }

        return matrix;
    }

    // Gauss-Jordan elimination with partial pivoting.
    private static double[] Invert(double[] matrix, int n)
    {
        var a = (double[])matrix.Clone();
        var inverse = new double[n * n];
        for (var i = 0; i < n; i++)
            inverse[(i * n) + i] = 1;
        for (var column = 0; column < n; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < n; row++)
            {
                if (Math.Abs(a[(row * n) + column]) > Math.Abs(a[(pivot * n) + column]))
                    pivot = row;
            }

            Swap(a, n, pivot, column);
            Swap(inverse, n, pivot, column);
            var scale = 1 / a[(column * n) + column];
            for (var k = 0; k < n; k++)
            {
                a[(column * n) + k] *= scale;
                inverse[(column * n) + k] *= scale;
            }

            for (var row = 0; row < n; row++)
            {
                var factor = a[(row * n) + column];
                if (row == column || factor == 0)
                    continue;
                for (var k = 0; k < n; k++)
                {
                    a[(row * n) + k] -= factor * a[(column * n) + k];
                    inverse[(row * n) + k] -= factor * inverse[(column * n) + k];
                }
            }
        }

        return inverse;
    }

    private static void Swap(double[] matrix, int n, int a, int b)
    {
        if (a == b)
            return;
        for (var k = 0; k < n; k++)
            (matrix[(a * n) + k], matrix[(b * n) + k]) = (matrix[(b * n) + k], matrix[(a * n) + k]);
    }
}
