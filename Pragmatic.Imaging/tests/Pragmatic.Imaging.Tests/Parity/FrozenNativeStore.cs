using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Pragmatic.Imaging.Tests.Parity;

/// <summary>
///     What the native library returned, call by call, recorded while it still shipped and kept under
///     <c>References/Native</c>: one line of <c>recordings.tsv</c> a call, and the output's bytes beside it only
///     where a test compares them within a tolerance. A call is named by its operation, its arguments and the
///     exact bytes it was given, so a test whose input changes finds no recording and fails, instead of
///     comparing against the answer to a different question.
/// </summary>
internal static class FrozenNativeStore
{
    internal static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Native");

    internal const string TableName = "recordings.tsv";

    /// <summary>
    ///     One call's answer. <see cref="Sha256" /> and <see cref="Length" /> describe the output; the measures, where a
    ///     test records them, are those of the output decoded by SkiaSharp against the input, by SSIM of luma, PSNR and
    ///     mean CIEDE2000; <see cref="Bytes" /> is null unless the bytes were kept.
    /// </summary>
    internal sealed record Recording(bool Refused, int Width, int Height, int Length, string Sha256, double? Ssim, double? Psnr, double? DeltaE, byte[]? Bytes);

    private static readonly Lazy<Dictionary<string, Recording>> Table = new(Load);

    public static string Key(string operation, string arguments, ReadOnlySpan<byte> input)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{operation}\n{arguments}\n"));
        hash.AppendData(input);
        return $"{operation}-{Convert.ToHexStringLower(hash.GetHashAndReset())[..20]}";
    }

    public static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static Recording Read(string key)
    {
        if (!Table.Value.TryGetValue(key, out var recording))
            throw new InvalidOperationException($"No recording of the native library for {key}: the input differs from the one recorded.");
        return recording;
    }

    private static Dictionary<string, Recording> Load()
    {
        var table = new Dictionary<string, Recording>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(Path.Combine(Directory, TableName)))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;

            var f = line.Split('\t');
            table.Add(f[0], new Recording(f[1] == "refused", Parse(f[2]), Parse(f[3]), Parse(f[4]), f[5],
                ParseMeasure(f[6]), ParseMeasure(f[7]), ParseMeasure(f[8]), f[9] == "-" ? null : ReadBytes(Path.Combine(Directory, f[9]))));
        }

        return table;
    }

    private static byte[] ReadBytes(string path)
    {
        using var file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static int Parse(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    private static double? ParseMeasure(string value) => value == "-" ? null : double.Parse(value, CultureInfo.InvariantCulture);
}
