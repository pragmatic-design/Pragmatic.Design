namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     A sampled function (ISO 32000-1 §7.10.2, type 0): a table of samples over a grid of the inputs, each input encoded
///     onto its axis of the grid and the outputs read by multilinear interpolation between the corners of the cell it falls
///     in, then decoded into their range. A cubic order is read as linear: the spline only smooths between samples.
/// </summary>
internal sealed class SampledFunction : PdfFunction
{
    private readonly int[] _size;
    private readonly float[] _encode;
    private readonly float[] _decode;
    private readonly float[] _samples;
    private readonly float _maximum;

    // samples: the table as read from the stream, every output of each grid point, the first input varying fastest; bits: the
    // depth each sample was stored at, whose top value decodes to the high end of the decode range.
    public SampledFunction(float[] domain, float[] range, int[] size, float[] encode, float[] decode, float[] samples, int bits)
        : base(domain, range, range.Length / 2)
    {
        _size = size;
        _encode = encode;
        _decode = decode;
        _samples = samples;
        _maximum = bits >= 32 ? uint.MaxValue : (1L << bits) - 1;
    }

    protected override void Compute(ReadOnlySpan<float> input, Span<float> output)
    {
        var inputs = _size.Length;
        Span<int> cell = stackalloc int[inputs];
        Span<float> fraction = stackalloc float[inputs];
        for (var i = 0; i < inputs; i++)
        {
            var (low, high) = Domain(i);
            var e = high > low ? _encode[2 * i] + (input[i] - low) * (_encode[2 * i + 1] - _encode[2 * i]) / (high - low) : _encode[2 * i];
            e = Math.Clamp(e, 0f, _size[i] - 1);
            var floor = Math.Min((int)e, Math.Max(_size[i] - 2, 0));
            cell[i] = floor;
            fraction[i] = _size[i] > 1 ? e - floor : 0f;
        }

        var outputs = output.Length;
        for (var o = 0; o < outputs; o++)
        {
            var value = 0f;
            // Each corner of the cell, weighted by how near the point is to it along every axis.
            for (var corner = 0; corner < 1 << inputs; corner++)
            {
                var weight = 1f;
                var index = 0;
                var stride = 1;
                for (var i = 0; i < inputs; i++)
                {
                    var up = (corner >> i & 1) == 1;
                    if (up && _size[i] == 1)
                    {
                        weight = 0f;
                        break;
                    }

                    weight *= up ? fraction[i] : 1f - fraction[i];
                    index += (cell[i] + (up ? 1 : 0)) * stride;
                    stride *= _size[i];
                }

                if (weight > 0f)
                    value += weight * _samples[index * outputs + o];
            }

            output[o] = _decode[2 * o] + value * (_decode[2 * o + 1] - _decode[2 * o]) / _maximum;
        }
    }
}
