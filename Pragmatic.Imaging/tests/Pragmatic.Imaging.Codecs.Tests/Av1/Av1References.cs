using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Avif;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The AV1 references (<c>References/Av1</c>, provenance in its manifest): still pictures aomenc wrote and AVIF files
///     the native encoder wrote, each with the syntax libaom decoded from it.
/// </summary>
internal static class Av1References
{
    public static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Av1");

    public static TheoryData<string> All()
    {
        var names = new TheoryData<string>();
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, "*.syntax.gz").Order(StringComparer.Ordinal))
            names.Add(Path.GetFileName(path)[..^".syntax.gz".Length]);
        return names;
    }

    /// <summary>The OBUs of a reference: the file itself, or the primary item of an AVIF file.</summary>
    public static byte[] Obus(string name)
    {
        var file = File.ReadAllBytes(Path.Combine(Directory, name));
        return name.EndsWith(".avif", StringComparison.Ordinal)
            ? AvifContainer.Read(file).Primary.Data(file).ToArray()
            : file;
    }

    /// <summary>The lines libaom printed decoding the reference.</summary>
    public static string[] Syntax(string name) => ReadLines(Path.Combine(Directory, name + ".syntax.gz"));

    public static string[] ReadLines(string gzipPath)
    {
        using var stream = new GZipStream(File.OpenRead(gzipPath), CompressionMode.Decompress);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            lines.Add(line);
        return [.. lines];
    }
}
