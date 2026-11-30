using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The EXIF this module writes, read back by ExifTool 13.64 (References/Exif/exiftool-written.json,
///     <c>scripts/visual-references.py exif-written</c>). Every JPEG and PNG fixture is written with an Artist set, and every
///     one carrying GPS without it:
///     <list type="bullet">
///         <item>ExifTool read the very bytes written now: their SHA-256 is the one it recorded;</item>
///         <item>it finds every tag of the source, the maker's own groups included, with the same value, and no other;</item>
///         <item>it finds the Artist set, and after <see cref="ImageMetadata.RemoveGps" /> no GPS tag at all;</item>
///         <item>a JPEG's segments other than the EXIF, and its entropy-coded data, are the source's byte for byte.</item>
///     </list>
/// </summary>
public class ExifIsWrittenAsExifToolReadsItTests
{
    public const string Artist = "Written by Pragmatic.Imaging";

    // Set by the reference script: the files are written there for ExifTool to read, instead of being checked.
    private const string OutputVariable = "PRAGMATIC_EXIF_WRITTEN_TO";

    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Exif");

    public static TheoryData<string> Written()
    {
        var data = new TheoryData<string>();
        foreach (var record in Read("exiftool.json"))
        {
            var file = record.GetProperty("SourceFile").GetString()!;
            if (!file.EndsWith(".jpg", StringComparison.Ordinal) && !file.EndsWith(".png", StringComparison.Ordinal))
                continue;
            data.Add($"edited/{file}");
            if (record.EnumerateObject().Any(p => p.Name.StartsWith("GPS:", StringComparison.Ordinal)))
                data.Add($"nogps/{file}");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_read_these_very_bytes(string name)
    {
        var written = Write(name);
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } directory)
        {
            var path = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, written);
            return;
        }

        var recorded = Record(name).GetProperty("Sha256").GetString();
        Convert.ToHexStringLower(SHA256.HashData(written)).Should().Be(recorded,
            $"{name} is no longer the file ExifTool read: python -I scripts/visual-references.py exif-written reads the new one");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_finds_every_tag_of_the_source_and_the_change(string name)
    {
        var kind = name[..name.IndexOf('/')];
        var written = Tags(Record(name));
        var source = Tags(Record(Source(name)));

        var problems = new List<string>();
        foreach (var (tag, value) in source)
        {
            if (Changes(kind, tag))
                continue;
            if (!written.TryGetValue(tag, out var after))
                problems.Add($"{tag} is gone");
            else if (after != value)
                problems.Add($"{tag} is {after}, was {value}");
        }

        foreach (var tag in written.Keys)
        {
            if (!source.ContainsKey(tag) && !Changes(kind, tag))
                problems.Add($"{tag} is new");
        }

        if (kind == "edited")
        {
            if (!written.TryGetValue("IFD0:Artist", out var artist) || artist != JsonSerializer.Serialize(Artist))
                problems.Add($"IFD0:Artist is {artist ?? "missing"}");
        }
        else
        {
            problems.AddRange(written.Keys.Where(IsGps).Select(t => $"{t} is still there"));
            source.Keys.Any(IsGps).Should().BeTrue($"{Source(name)} carries GPS for its removal to show");
        }

        problems.Should().BeEmpty($"{name}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void Everything_but_the_exif_is_the_source_byte_for_byte(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(Files, Source(name)));
        var written = Write(name);

        WithoutExif(written).Should().Equal(WithoutExif(source));
        ImageMetadata.Read(written).Exif!.Thumbnail.ToArray().Should().Equal(ImageMetadata.Read(source).Exif!.Thumbnail.ToArray());
    }

    // Tags a change is expected to touch: the one set or removed, and where the thumbnail lies, which moves with every
    // block rewritten (its bytes are checked to be the source's).
    private static bool Changes(string kind, string tag) =>
        tag == "IFD1:ThumbnailOffset" || (kind == "edited" ? tag == "IFD0:Artist" : IsGps(tag));

    private static bool IsGps(string tag) => tag.StartsWith("GPS:", StringComparison.Ordinal) || tag.StartsWith("Composite:GPS", StringComparison.Ordinal);

    private static string Source(string name) => name[(name.IndexOf('/') + 1)..];

    private static byte[] Write(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(Files, Source(name)));
        return name.StartsWith("edited/", StringComparison.Ordinal)
            ? ImageMetadata.EditExif(source, exif => exif.SetText(ExifIfd.Image, ExifTags.Artist, Artist))
            : ImageMetadata.RemoveGps(source);
    }

    // Every tag ExifTool read, as group:name to its value's JSON.
    private static Dictionary<string, string> Tags(JsonElement record)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in record.EnumerateObject())
        {
            if (property.Name is "SourceFile" or "Sha256")
                continue;
            tags[property.Name] = property.Value.TryGetProperty("val", out var value) ? value.GetRawText() : property.Value.GetRawText();
        }

        return tags;
    }

    // The file without its EXIF block: a JPEG without its APP1 Exif segments, a PNG without its eXIf chunks.
    private static byte[] WithoutExif(byte[] file)
    {
        var kept = new List<byte>();
        if (file[0] == 0xFF)
        {
            kept.AddRange(file.AsSpan(0, 2));
            var at = 2;
            while (file[at + 1] != 0xDA)
            {
                var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 2));
                var exif = file[at + 1] == 0xE1 && file.AsSpan(at + 4).StartsWith("Exif\0\0"u8);
                if (!exif)
                    kept.AddRange(file.AsSpan(at, length));
                at += length;
            }

            kept.AddRange(file.AsSpan(at));
            return [.. kept];
        }

        kept.AddRange(file.AsSpan(0, 8));
        for (var at = 8; at < file.Length;)
        {
            var length = 12 + BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            if (!file.AsSpan(at + 4).StartsWith("eXIf"u8))
                kept.AddRange(file.AsSpan(at, length));
            at += length;
        }

        return [.. kept];
    }

    private static JsonElement Record(string file) =>
        Read("exiftool-written.json").Single(r => r.GetProperty("SourceFile").GetString() == file);

    private static List<JsonElement> Read(string json)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, json)));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
