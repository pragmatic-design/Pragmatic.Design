using System.Text.Json;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The EXIF of real camera and phone files, ExifTool's own test images, against what ExifTool 13.64 reads from them
///     (References/Exif/exiftool.json, scripts/visual-references.py exif):
///     <list type="bullet">
///         <item>
///             every tag ExifTool lists in IFD0, IFD1, the Exif, GPS and interoperability directories is read, in the
///             same directory, and every tag read is one ExifTool lists. The directory pointers are structure, which
///             neither lists, and the maker note is a tag here and decoded into the maker's own group by ExifTool;
///         </item>
///         <item>every text value is ExifTool's, and every single number whose value ExifTool does not convert;</item>
///         <item>the typed properties give ExifTool's values, the GPS position signed as its composite tags sign it.</item>
///     </list>
/// </summary>
public class ExifIsReadAsExifToolReadsItTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Exif");

    private static readonly Dictionary<string, ExifIfd> Groups = new()
    {
        ["IFD0"] = ExifIfd.Image,
        ["IFD1"] = ExifIfd.Thumbnail,
        ["ExifIFD"] = ExifIfd.Exif,
        ["GPS"] = ExifIfd.Gps,
        ["InteropIFD"] = ExifIfd.Interoperability,
    };

    // Tags whose number ExifTool converts even without print conversion (-n): APEX values, GPS degrees, minutes and
    // seconds turned into decimal degrees, and the thumbnail's offset, which it gives from the file's start where the
    // block stores it from the TIFF header's.
    private static readonly HashSet<(ExifIfd, int)> Converted =
    [
        (ExifIfd.Exif, 0x9201), (ExifIfd.Exif, 0x9202), (ExifIfd.Exif, 0x9205),
        (ExifIfd.Gps, 0x0002), (ExifIfd.Gps, 0x0004), (ExifIfd.Gps, 0x0014), (ExifIfd.Gps, 0x0016),
        (ExifIfd.Thumbnail, 0x0201),
    ];

    // Tags ExifTool decodes into a group of their own rather than listing under EXIF: the maker note (the maker's group),
    // PrintIM, an IPTC block and an ICC profile kept in a TIFF's IFD0. They are EXIF entries here, read as stored.
    private static readonly HashSet<int> DecodedElsewhere = [0x927C, 0xC4A5, 0x83BB, 0x8773];

    private static readonly HashSet<(ExifIfd, int)> Trimmed = [(ExifIfd.Image, 0x010F), (ExifIfd.Image, 0x0110), (ExifIfd.Image, 0x0131)];

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Files);

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (var record in ExifTool())
            data.Add(record.GetProperty("SourceFile").GetString()!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_tag_reads_as_exiftool_reads_it(string file)
    {
        var expected = ExifTool().Single(r => r.GetProperty("SourceFile").GetString() == file);
        var exif = ImageMetadata.Read(File.ReadAllBytes(Path.Combine(Files, file))).Exif;
        exif.Should().NotBeNull($"{file} carries EXIF");

        var problems = new List<string>();
        var listed = new HashSet<(ExifIfd, int)>();
        foreach (var property in expected.EnumerateObject())
        {
            var colon = property.Name.IndexOf(':');
            if (colon < 0 || !Groups.TryGetValue(property.Name[..colon], out var ifd)
                || property.Value.GetProperty("id").ValueKind != JsonValueKind.Number)
                continue;
            var tag = property.Value.GetProperty("id").GetInt32();
            listed.Add((ifd, tag));
            var value = property.Value.GetProperty("val");
            var entry = exif!.Find(ifd, (ushort)tag);
            if (entry is null)
            {
                problems.Add($"{property.Name} (0x{tag:X4}) is not read");
                continue;
            }

            Compare(property.Name, entry, value, problems);
        }

        foreach (var entry in exif!.Entries)
        {
            if (!listed.Contains((entry.Ifd, entry.Tag)) && !DecodedElsewhere.Contains(entry.Tag))
                problems.Add($"{entry.Ifd} 0x{entry.Tag:X4} is read, and ExifTool does not list it");
        }

        Typed(expected, exif, problems);
        problems.Should().BeEmpty($"{file}: {string.Join("; ", problems)}");
    }

    private static void Compare(string name, ExifEntry entry, JsonElement value, List<string> problems)
    {
        if (entry.Type == ExifType.Ascii)
        {
            var expected = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
            // ExifTool trims the padding of the maker, model and software fields, which the raw entry keeps, and joins the
            // copyright's photographer and editor, which the typed Copyright reproduces and is checked as.
            if (entry.Ifd == ExifIfd.Image && entry.Tag == 0x8298)
                return;
            var text = Trimmed.Contains((entry.Ifd, entry.Tag)) ? entry.Text?.TrimEnd(' ') : entry.Text;
            if (text != expected)
                problems.Add($"{name} reads \"{text}\", ExifTool \"{expected}\"");
            return;
        }

        if (value.ValueKind != JsonValueKind.Number || entry.Count != 1 || Converted.Contains((entry.Ifd, entry.Tag)))
            return;
        // A one-byte Undefined value, as FileSource and SceneType are, ExifTool gives as that byte's number.
        double? number = entry.Type == ExifType.Undefined ? entry.Value[0] : entry.First;
        if (number is not { } actual || !Close(actual, value.GetDouble()))
            problems.Add($"{name} reads {number}, ExifTool {value.GetRawText()}");
    }

    private static void Typed(JsonElement expected, ExifData exif, List<string> problems)
    {
        Text("IFD0:Make", exif.Make);
        Text("IFD0:Model", exif.Model);
        Text("IFD0:Software", exif.Software);
        Text("IFD0:Artist", exif.Artist);
        Text("IFD0:Copyright", exif.Copyright);
        Text("ExifIFD:LensMake", exif.LensMake);
        Text("ExifIFD:LensModel", exif.LensModel);
        Text("ExifIFD:DateTimeOriginal", exif.DateTaken?.ToString("yyyy:MM:dd HH:mm:ss"));
        Number("IFD0:Orientation", exif.Orientation);
        Number("ExifIFD:ExposureTime", exif.ExposureTime);
        Number("ExifIFD:FNumber", exif.FNumber);
        Number("ExifIFD:ISO", exif.Iso);
        Number("ExifIFD:FocalLength", exif.FocalLength);
        Number("Composite:GPSLatitude", exif.Gps?.Latitude);
        Number("Composite:GPSLongitude", exif.Gps?.Longitude);
        Number("Composite:GPSAltitude", exif.Gps?.Altitude);
        Number("IFD1:ThumbnailLength", exif.HasThumbnail ? exif.Thumbnail.Length : null);

        void Text(string tag, string? actual)
        {
            var wanted = Value(tag) is { } v ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText() : null;
            if (actual != wanted)
                problems.Add($"typed {tag} gives \"{actual}\", ExifTool \"{wanted}\"");
        }

        void Number(string tag, double? actual)
        {
            var value = Value(tag);
            double? wanted = value is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
            if (wanted is null && value is not null)
                return; // ExifTool gives text there ("inf", "undef"): nothing to compare a number with
            if (wanted is null != actual is null || (wanted is { } w && actual is { } a && !Close(a, w)))
                problems.Add($"typed {tag} gives {actual}, ExifTool {value?.GetRawText()}");
        }

        JsonElement? Value(string tag) => expected.TryGetProperty(tag, out var p) ? p.GetProperty("val") : null;
    }

    // ExifTool prints 15 significant digits.
    private static bool Close(double actual, double expected) => Math.Abs(actual - expected) <= 1e-9 * Math.Max(1, Math.Abs(expected));

    private static List<JsonElement> ExifTool()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, "exiftool.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
