using System.Text;
using System.Text.Json;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Codecs.Tests.Jpeg2000;

/// <summary>
///     The JPEG 2000 references (References/Jpeg2000, written by scripts/jpeg2000-references): each codestream or JP2 file
///     beside OpenJPEG's decode of it, as one PGM, PPM or PAM, or as one PGM per component when the components differ in size.
/// </summary>
internal static class Jpeg2000References
{
    public static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg2000");

    /// <summary>The codestreams and JP2 files, by file name.</summary>
    public static IEnumerable<string> Inputs() =>
        Directory.EnumerateFiles(Files, "*.j2k").Concat(Directory.EnumerateFiles(Files, "*.jp2")).Select(Path.GetFileName).Order()!;

    public static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(Files, file));

    /// <summary>OpenJPEG's decode of <paramref name="input" />: each channel, and whether the decode is the image coded.</summary>
    public static (Channel[] Channels, bool Lossless) Decoded(string input)
    {
        var name = Path.GetFileNameWithoutExtension(input);
        var whole = new[] { ".pgm", ".ppm", ".pam" }.Select(e => name + e).Where(f => File.Exists(Path.Combine(Files, f))).ToArray();
        var files = whole.Length == 1
            ? whole
            : Directory.EnumerateFiles(Files, name + ".c*.pgm").Select(Path.GetFileName).Order().ToArray()!;
        if (files.Length == 0)
            throw new InvalidOperationException($"{input} has no decoded reference beside it.");
        return ([.. files.SelectMany(f => ReadPnm(Path.Combine(Files, f!)))], files.All(f => IsLossless(f!)));
    }

    private static bool IsLossless(string reference)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, ReferenceManifest.FileName)));
        return manifest.RootElement.GetProperty("references").GetProperty(reference).GetProperty("lossless").GetBoolean();
    }

    // A binary PGM, PPM or PAM, its samples split into channels.
    private static Channel[] ReadPnm(string path)
    {
        var data = File.ReadAllBytes(path);
        var position = 0;
        int width, height, maxval, count;
        if (data[0] == 'P' && data[1] == '7')
        {
            var end = Encoding.ASCII.GetString(data).IndexOf("ENDHDR\n", StringComparison.Ordinal);
            var fields = Encoding.ASCII.GetString(data, 0, end).Split('\n').Skip(1).Select(l => l.Split(' ')).Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => p[1]);
            (width, height, maxval, count) = (int.Parse(fields["WIDTH"]), int.Parse(fields["HEIGHT"]), int.Parse(fields["MAXVAL"]), int.Parse(fields["DEPTH"]));
            position = end + "ENDHDR\n".Length;
        }
        else
        {
            var fields = new string[4];
            for (var f = 0; f < 4; f++)
            {
                while (char.IsWhiteSpace((char)data[position]) || data[position] == '#')
                {
                    // OpenJPEG writes a comment line after the magic number.
                    if (data[position] == '#')
                        position = Array.IndexOf(data, (byte)'\n', position);
                    position++;
                }

                var start = position;
                while (!char.IsWhiteSpace((char)data[position]))
                    position++;
                fields[f] = Encoding.ASCII.GetString(data, start, position - start);
            }

            position++;
            (width, height, maxval, count) = (int.Parse(fields[1]), int.Parse(fields[2]), int.Parse(fields[3]), fields[0] == "P6" ? 3 : 1);
        }

        var bytes = maxval > 255 ? 2 : 1;
        var channels = new Channel[count];
        for (var c = 0; c < count; c++)
        {
            var samples = new int[width * height];
            for (var i = 0; i < samples.Length; i++)
            {
                var at = position + (i * count + c) * bytes;
                samples[i] = bytes == 2 ? data[at] << 8 | data[at + 1] : data[at];
            }

            channels[c] = new Channel(width, height, maxval, samples);
        }

        return channels;
    }

    public sealed record Channel(int Width, int Height, int MaxValue, int[] Samples);
}
