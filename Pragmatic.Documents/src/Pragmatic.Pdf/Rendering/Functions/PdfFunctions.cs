using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     Reads a function object (ISO 32000-1 §7.10) into a <see cref="PdfFunction" />: a dictionary for types 2 and 3, a
///     stream for types 0 and 4, or, where the caller allows it, an array of one-output functions. Null for one that is
///     malformed (a missing domain, a range of the wrong length, a table shorter than its grid, a program that does not
///     compile) or nested past a depth limit; the caller then draws as if the function were absent.
/// </summary>
internal static class PdfFunctions
{
    private const int MaxDepth = 8;
    private const int MaxSampledInputs = 8;

    /// <summary>The function <paramref name="value" /> holds, an array of functions read as one when <paramref name="arrays" />.</summary>
    public static PdfFunction? Load(PdfDocumentReader reader, PdfObject? value, bool arrays = false, int depth = 0)
    {
        if (depth > MaxDepth)
            return null;
        var resolved = reader.Resolve(value);
        if (arrays && resolved is PdfArray { Count: > 0 and <= PdfFunction.MaxArity } array)
        {
            var functions = new PdfFunction[array.Count];
            for (var i = 0; i < functions.Length; i++)
            {
                if (Load(reader, array[i], false, depth + 1) is not { Outputs: 1 } one || (i > 0 && one.Inputs != functions[0].Inputs))
                    return null;
                functions[i] = one;
            }

            var domain = new float[2 * functions[0].Inputs];
            for (var i = 0; i < functions[0].Inputs; i++)
                (domain[2 * i], domain[2 * i + 1]) = functions[0].Domain(i);
            return new FunctionArray(domain, functions);
        }

        if (resolved is not PdfDictionary dictionary || Numbers(reader, dictionary["Domain"]) is not { Length: >= 2 } domainOf || domainOf.Length % 2 != 0
            || domainOf.Length / 2 > PdfFunction.MaxArity)
            return null;
        var range = Numbers(reader, dictionary["Range"]);
        if (range is not null && (range.Length % 2 != 0 || range.Length == 0 || range.Length / 2 > PdfFunction.MaxArity))
            return null;
        try
        {
            return (reader.Resolve(dictionary["FunctionType"]) as PdfNumber)?.Value switch
            {
                0 when dictionary is PdfStream stream && range is not null => Sampled(reader, stream, domainOf, range),
                2 when domainOf.Length == 2 => Exponential(reader, dictionary, domainOf, range),
                3 when domainOf.Length == 2 => Stitching(reader, dictionary, domainOf, range, depth),
                4 when dictionary is PdfStream program && range is not null => PostScriptCompiler.Compile(program.Decode().Span) is { } code
                    ? new PostScriptFunction(domainOf, range, code)
                    : null,
                _ => null,
            };
        }
        catch (PdfReadException)
        {
            return null; // the stream's data does not decode: the function is absent
        }
    }

    private static ExponentialFunction? Exponential(PdfDocumentReader reader, PdfDictionary dictionary, float[] domain, float[]? range)
    {
        var c0 = Numbers(reader, dictionary["C0"]) ?? [0f];
        var c1 = Numbers(reader, dictionary["C1"]) ?? [1f];
        if (c0.Length != c1.Length || c0.Length == 0 || c0.Length > PdfFunction.MaxArity || reader.Resolve(dictionary["N"]) is not PdfNumber n
            || !double.IsFinite(n.Value))
            return null;
        return new ExponentialFunction(domain, range, c0, c1, (float)n.Value);
    }

    private static StitchingFunction? Stitching(PdfDocumentReader reader, PdfDictionary dictionary, float[] domain, float[]? range, int depth)
    {
        if (reader.Resolve(dictionary["Functions"]) is not PdfArray { Count: > 0 and <= 256 } list)
            return null;
        var functions = new PdfFunction[list.Count];
        for (var i = 0; i < functions.Length; i++)
        {
            if (Load(reader, list[i], false, depth + 1) is not { Inputs: 1 } piece || (i > 0 && piece.Outputs != functions[0].Outputs))
                return null;
            functions[i] = piece;
        }

        var bounds = Numbers(reader, dictionary["Bounds"]) ?? [];
        var encode = Numbers(reader, dictionary["Encode"]);
        if (bounds.Length != functions.Length - 1 || encode is null || encode.Length != 2 * functions.Length)
            return null;
        for (var i = 1; i < bounds.Length; i++)
        {
            if (bounds[i] < bounds[i - 1])
                return null;
        }

        return new StitchingFunction(domain, range, functions, bounds, encode);
    }

    private static SampledFunction? Sampled(PdfDocumentReader reader, PdfStream stream, float[] domain, float[] range)
    {
        var inputs = domain.Length / 2;
        var outputs = range.Length / 2;
        var bits = stream.IntegerOf("BitsPerSample", 0);
        if (inputs > MaxSampledInputs || bits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32) || Numbers(reader, stream["Size"]) is not { } sizeOf
            || sizeOf.Length != inputs)
            return null;

        var size = new int[inputs];
        long points = 1;
        for (var i = 0; i < inputs; i++)
        {
            size[i] = (int)sizeOf[i];
            if (size[i] < 1)
                return null;
            points *= size[i];
            if (points * outputs > reader.Budget.Limits.MaxDecodedLength / 4)
                return null;
        }

        var encode = Numbers(reader, stream["Encode"]);
        if (encode is null || encode.Length != 2 * inputs)
        {
            encode = new float[2 * inputs];
            for (var i = 0; i < inputs; i++)
                encode[2 * i + 1] = size[i] - 1;
        }

        var decode = Numbers(reader, stream["Decode"]);
        if (decode is null || decode.Length != range.Length)
            decode = range;

        var data = stream.Decode().Span;
        var samples = new float[points * outputs];
        long bit = 0;
        for (var i = 0; i < samples.Length; i++, bit += bits)
        {
            if ((bit + bits + 7) / 8 > data.Length)
                return null;
            samples[i] = Read(data, bit, bits);
        }

        return new SampledFunction(domain, range, size, encode, decode, samples, bits);
    }

    // `bits` bits from bit `at`, most significant first.
    private static float Read(ReadOnlySpan<byte> data, long at, int bits)
    {
        ulong value = 0;
        for (var b = 0; b < bits; b++)
        {
            var position = at + b;
            value = (value << 1) | (uint)((data[(int)(position >> 3)] >> (7 - (int)(position & 7))) & 1);
        }

        return value;
    }

    /// <summary>An array of finite numbers, or null when the value is not one.</summary>
    public static float[]? Numbers(PdfDocumentReader reader, PdfObject? value)
    {
        if (reader.Resolve(value) is not PdfArray array)
            return null;
        var numbers = new float[array.Count];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (reader.Resolve(array[i]) is not PdfNumber number || !double.IsFinite(number.Value))
                return null;
            numbers[i] = (float)number.Value;
        }

        return numbers;
    }
}
