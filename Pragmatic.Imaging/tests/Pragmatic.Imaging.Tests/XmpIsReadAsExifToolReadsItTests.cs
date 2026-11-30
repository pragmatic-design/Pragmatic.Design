using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The XMP of ExifTool's own test images and packets against what ExifTool 13.64 reads from them
///     (References/Xmp/exiftool.json, <c>scripts/visual-references.py xmp</c>):
///     <list type="bullet">
///         <item>the packet found is the one ExifTool extracts, byte for byte (<c>-b -XMP</c>);</item>
///         <item>
///             every property, written in the shape ExifTool gives with <c>-struct</c> (structures as objects, arrays as
///             arrays, a language alternative as one key a language), is the value ExifTool reads, and no property is read
///             that ExifTool does not list;
///         </item>
///         <item>the typed properties give ExifTool's values.</item>
///     </list>
/// </summary>
public partial class XmpIsReadAsExifToolReadsItTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Xmp");

    // ExifTool names a namespace by its URI, whatever prefix a packet binds it to (XMP.pm, %nsURI); a namespace it does not
    // know keeps the packet's prefix.
    private static readonly Dictionary<string, string> Groups = new()
    {
        ["adobe:ns:meta/"] = "x",
        ["http://purl.org/dc/elements/1.1/"] = "dc",
        ["http://ns.adobe.com/xap/1.0/"] = "xmp",
        ["http://ns.adobe.com/xap/1.0/mm/"] = "xmpMM",
        ["http://ns.adobe.com/xap/1.0/rights/"] = "xmpRights",
        ["http://ns.adobe.com/xap/1.0/bj/"] = "xmpBJ",
        ["http://ns.adobe.com/photoshop/1.0/"] = "photoshop",
        ["http://ns.adobe.com/exif/1.0/"] = "exif",
        ["http://ns.adobe.com/exif/1.0/aux/"] = "aux",
        ["http://ns.adobe.com/tiff/1.0/"] = "tiff",
        ["http://ns.adobe.com/xmp/note/"] = "xmpNote",
        ["http://ns.adobe.com/pdf/1.3/"] = "pdf",
        ["http://ns.adobe.com/pdfx/1.3/"] = "pdfx",
        ["http://ns.adobe.com/hdr-gain-map/1.0/"] = "hdrgm",
        ["http://iptc.org/std/Iptc4xmpCore/1.0/xmlns/"] = "iptcCore",
        ["http://iptc.org/std/Iptc4xmpExt/2008-02-29/"] = "iptcExt",
        ["http://ns.camerabits.com/photomechanic/1.0/"] = "photomech",
        ["http://ns.useplus.org/ldf/xmp/1.0/"] = "plus",
        ["http://creativecommons.org/ns#"] = "cc",
        ["http://www.metadataworkinggroup.com/schemas/keywords/"] = "mwg-kw",
        ["http://www.metadataworkinggroup.com/schemas/regions/"] = "mwg-rs",
        ["http://ns.google.com/photos/1.0/camera/"] = "GCamera",
        ["http://ns.google.com/photos/1.0/container/"] = "GContainer",
        // XMP6.xmp binds one prefix to two namespaces; ExifTool keeps it for the first and names the second tmp0.
        ["http://testtag.com/fish/1.0/"] = "xxxx",
        ["http://testtag.com/feline/1.0/"] = "tmp0",
    };

    // Properties ExifTool lists under a name of its own rather than the property's (its tag tables).
    private static readonly Dictionary<(string Group, string Name), string> Renamed = new()
    {
        [("exif", "PixelXDimension")] = "ExifImageWidth",
        [("exif", "PixelYDimension")] = "ExifImageHeight",
        [("exif", "ExposureBiasValue")] = "ExposureCompensation",
        [("tiff", "ImageLength")] = "ImageHeight",
        [("photoshop", "ICCProfile")] = "ICCProfileName",
        [("plus", "Version")] = "PLUSVersion",
        [("GCamera", "HdrPlusMakernote")] = "HDRPlusMakerNote",
        [("GContainer", "Directory")] = "ContainerDirectory",
        [("mwg-kw", "Keywords")] = "KeywordInfo",
        [("mwg-rs", "Regions")] = "RegionInfo",
    };

    // Properties ExifTool defines as plain text, whose language alternatives it lists as an array of their values.
    private static readonly HashSet<string> AlternativesListed = ["XMP-cc:AttributionName"];

    // Values ExifTool converts even with -n: Photo Mechanic's IPTC-style time to an XMP one.
    private static readonly Dictionary<string, Func<string, string>> Rewritten = new()
    {
        ["XMP-photomech:TimeCreated"] = t => t.Length == 11 ? $"{t[..2]}:{t[2..4]}:{t[4..6]}{t[6..9]}:{t[9..]}" : t,
    };

    // Properties left out on purpose, by file. XMP3.xmp shares one node between properties with rdf:nodeID, which RDF allows
    // and XMP does not (the file says so itself); this reader does not resolve it, and ExifTool merges the node's fields
    // into each property that names it.
    private static readonly Dictionary<string, string> NotXmp = new() { ["XMP3.xmp"] = "XMP-ph:" };

    // APEX values ExifTool converts even with -n, as it does in EXIF: a shutter speed to seconds, an aperture to an f-number.
    private static readonly Dictionary<string, Func<double, double>> Apex = new()
    {
        ["XMP-exif:ShutterSpeedValue"] = v => Math.Pow(2, -v),
        ["XMP-exif:ApertureValue"] = v => Math.Pow(2, v / 2),
        ["XMP-exif:MaxApertureValue"] = v => Math.Pow(2, v / 2),
    };

    // PLUS writes its controlled values as URIs of its vocabulary, which ExifTool gives without the vocabulary's base.
    private const string PlusVocabulary = "http://ns.useplus.org/ldf/vocab/";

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
    public void The_packet_is_the_one_exiftool_extracts(string file)
    {
        var expected = Expected(file).GetProperty("Packet").GetString()!;
        var packet = Xmp(file).Packet.ToArray();

        Convert.ToBase64String(packet).Should().Be(expected["base64:".Length..]);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_property_reads_as_exiftool_reads_it(string file)
    {
        var expected = Expected(file);
        var actual = Shape(Xmp(file));

        var skipped = NotXmp.GetValueOrDefault(file);
        var problems = new List<string>();
        foreach (var property in expected.EnumerateObject())
        {
            if (property.Name is "SourceFile" or "Packet" || skipped is not null && property.Name.StartsWith(skipped, StringComparison.Ordinal))
                continue;
            if (!actual.TryGetPropertyValue(property.Name, out var value))
                problems.Add($"{property.Name} is not read");
            else
                Compare(property.Name, value, property.Value, problems);
        }

        foreach (var (name, _) in actual)
        {
            if (!expected.TryGetProperty(name, out _) && (skipped is null || !name.StartsWith(skipped, StringComparison.Ordinal)))
                problems.Add($"{name} is read, and ExifTool does not list it");
        }

        problems.Should().BeEmpty($"{file}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_typed_properties_give_exiftools_values(string file)
    {
        var expected = Expected(file);
        var xmp = Xmp(file);

        var problems = new List<string>();
        Text("XMP-dc:Title", xmp.Title);
        Text("XMP-dc:Description", xmp.Description);
        Text("XMP-dc:Rights", xmp.Rights);
        Texts("XMP-dc:Creator", xmp.Creators);
        Texts("XMP-dc:Subject", xmp.Keywords);
        Text("XMP-xmp:CreateDate", ExifToolDate(xmp.CreateDate) ?? xmp.CreateDate);
        Text("XMP-xmp:ModifyDate", ExifToolDate(xmp.ModifyDate) ?? xmp.ModifyDate);
        Text("XMP-xmp:CreatorTool", xmp.CreatorTool);
        Text("XMP-xmp:Label", xmp.Label);
        Text("XMP-photoshop:Headline", xmp.Headline);
        Text("XMP-photoshop:City", xmp.City);
        Text("XMP-photoshop:State", xmp.State);
        Text("XMP-photoshop:Country", xmp.Country);
        Text("XMP-photoshop:Credit", xmp.Credit);
        var rating = expected.TryGetProperty("XMP-xmp:Rating", out var r) ? r.GetDouble() : (double?)null;
        if (rating != xmp.Rating)
            problems.Add($"Rating is {xmp.Rating}, ExifTool {rating}");
        problems.Should().BeEmpty($"{file}: {string.Join("; ", problems)}");

        void Text(string tag, string? actual)
        {
            var wanted = expected.TryGetProperty(tag, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText() : null;
            if (actual != wanted)
                problems.Add($"{tag} gives \"{actual}\", ExifTool \"{wanted}\"");
        }

        void Texts(string tag, IReadOnlyList<string> actual)
        {
            string[] wanted = !expected.TryGetProperty(tag, out var v) ? []
                : v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetRawText())]
                : [v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText()];
            if (!actual.SequenceEqual(wanted))
                problems.Add($"{tag} gives [{string.Join(", ", actual)}], ExifTool [{string.Join(", ", wanted)}]");
        }
    }

    private static XmpData Xmp(string file)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Files, file));
        return file.EndsWith(".xmp", StringComparison.Ordinal) ? XmpReader.Read(bytes) : ImageMetadata.Read(bytes).Xmp!;
    }

    // The properties in ExifTool's -struct shape.
    private static JsonObject Shape(XmpData xmp)
    {
        var shape = new JsonObject();
        if (xmp.Toolkit is { } toolkit)
            shape["XMP-x:XMPToolkit"] = toolkit;
        if (xmp.About is { Length: > 0 } about)
            shape["XMP-rdf:About"] = about;
        foreach (var property in xmp.Properties)
            Add(shape, $"XMP-{Group(property)}:{Tag(property)}", property);
        return shape;
    }

    private static void Add(JsonObject owner, string key, XmpProperty property)
    {
        if (IsLanguageAlternative(property) && !AlternativesListed.Contains(key))
        {
            foreach (var item in property.Children)
                owner[LanguageKey(key, item.Language!)] = item.Value;
            return;
        }

        // An array of language alternatives: one array a language, its items' values in that language, up to the last item
        // that has one, and empty where an item before it has none.
        if (property.Kind is XmpPropertyKind.Bag or XmpPropertyKind.Seq && property.Children.Count > 0 && property.Children.All(IsLanguageAlternative))
        {
            var languages = property.Children.SelectMany(item => item.Children.Select(c => c.Language!)).Distinct().ToList();
            foreach (var language in languages)
            {
                var values = property.Children.Select(item => item.Children.FirstOrDefault(c => c.Language == language)?.Value).ToList();
                var last = values.FindLastIndex(v => v is not null);
                owner[LanguageKey(key, language)] = new JsonArray([.. values.Take(last + 1).Select(v => (JsonNode?)(v ?? ""))]);
            }

            return;
        }

        owner[key] = Node(property);
    }

    private static bool IsLanguageAlternative(XmpProperty property) =>
        property.Kind == XmpPropertyKind.Alt && property.Children.Count > 0 && property.Children.All(c => c.Language is not null);

    private static string LanguageKey(string key, string language) => language == "x-default" ? key : $"{key}-{language}";

    // A value in ExifTool's shape.
    private static JsonNode? Node(XmpProperty property)
    {
        switch (property.Kind)
        {
            case XmpPropertyKind.Simple:
                return property.Value;
            case XmpPropertyKind.Struct:
                // A field is named alone, whatever its namespace, except in an MWG region's Extensions, which ExifTool
                // defines as holding any schema's properties and names with their group.
                var extensions = property.Name == "Extensions" && Group(property) == "mwg-rs";
                var fields = new JsonObject();
                foreach (var field in property.Children)
                    Add(fields, extensions ? $"XMP-{Group(field)}:{Tag(field)}" : Tag(field), field);
                return fields;
            default:
                return new JsonArray([.. property.Children.Select(Node)]);
        }
    }

    private static string Group(XmpProperty property) => Groups.GetValueOrDefault(property.Namespace, property.Prefix);

    private static string Tag(XmpProperty property)
    {
        // ExifTool drops the U+2182 that Adobe's writers use to escape a character a name cannot hold (ↂ0020 for a space).
        var bare = property.Name.Replace("ↂ", "", StringComparison.Ordinal);
        var name = bare.Length == 0 ? bare : char.ToUpperInvariant(bare[0]) + bare[1..];
        return Renamed.GetValueOrDefault((Group(property), name), name);
    }

    private static void Compare(string path, JsonNode? actual, JsonElement expected, List<string> problems)
    {
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                if (actual is not JsonObject fields)
                {
                    problems.Add($"{path} is {actual?.ToJsonString() ?? "null"}, ExifTool a structure");
                    return;
                }

                foreach (var field in expected.EnumerateObject())
                {
                    if (!fields.TryGetPropertyValue(field.Name, out var value))
                        problems.Add($"{path}/{field.Name} is not read");
                    else
                        Compare($"{path}/{field.Name}", value, field.Value, problems);
                }

                foreach (var (name, _) in fields)
                {
                    if (!expected.TryGetProperty(name, out _))
                        problems.Add($"{path}/{name} is read, and ExifTool does not list it");
                }

                return;
            case JsonValueKind.Array:
                if (actual is not JsonArray items || items.Count != expected.GetArrayLength())
                {
                    problems.Add($"{path} is {actual?.ToJsonString() ?? "null"}, ExifTool {expected.GetRawText()}");
                    return;
                }

                var i = 0;
                foreach (var item in expected.EnumerateArray())
                {
                    Compare($"{path}[{i}]", items[i], item, problems);
                    i++;
                }

                return;
            default:
                var text = actual is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
                if (Apex.TryGetValue(path, out var convert) && Number(text) is { } apex)
                    text = convert(apex).ToString("R", CultureInfo.InvariantCulture);
                if (Rewritten.TryGetValue(path, out var rewrite) && text is not null)
                    text = rewrite(text);
                if (!Same(text, expected) && !SameBinary(text, expected))
                    problems.Add($"{path} is {(text is null ? actual?.ToJsonString() ?? "null" : $"\"{text}\"")}, ExifTool {expected.GetRawText()}");
                return;
        }
    }

    // A text read against ExifTool's value: a number it gives as a number (-n), a rational as its quotient, a GPS coordinate
    // in signed degrees, true or false as such, a date in its form, a PLUS vocabulary term without the vocabulary's base.
    private static bool Same(string? text, JsonElement expected) => expected.ValueKind switch
    {
        JsonValueKind.String => text == expected.GetString() || ExifToolDate(text) == expected.GetString()
                                || (text?.StartsWith(PlusVocabulary, StringComparison.Ordinal) == true && text[PlusVocabulary.Length..] == expected.GetString()),
        JsonValueKind.Number => Number(text) is { } n && Math.Abs(n - expected.GetDouble()) <= 1e-9 * Math.Max(1, Math.Abs(n)),
        JsonValueKind.True => string.Equals(text, "true", StringComparison.OrdinalIgnoreCase),
        JsonValueKind.False => string.Equals(text, "false", StringComparison.OrdinalIgnoreCase),
        _ => text is null,
    };

    // A value ExifTool holds as binary, Google's base64 HDR+ note, it gives as "(Binary data N bytes, ...)", N the value's
    // length as stored: the same length.
    private static bool SameBinary(string? text, JsonElement expected) =>
        text is not null && expected.ValueKind == JsonValueKind.String && BinaryData().Match(expected.GetString()!) is { Success: true } m
        && System.Text.Encoding.UTF8.GetByteCount(text) == int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\(Binary data (\d+) bytes")]
    private static partial Regex BinaryData();

    private static double? Number(string? text)
    {
        // An XMP GPS coordinate, "DDD,MM.mmk" or "DDD,MM,SSk", which ExifTool gives in signed degrees.
        if (text is not null && GpsCoordinate().Match(text) is { Success: true } gps)
        {
            var degrees = Parse(gps.Groups[1].Value) + Parse(gps.Groups[2].Value) / 60
                          + (gps.Groups[3].Success ? Parse(gps.Groups[3].Value) / 3600 : 0);
            return gps.Groups[4].Value is "S" or "W" ? -degrees : degrees;
        }

        if (text?.Split('/') is [var numerator, var denominator]
            && double.TryParse(numerator, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            && double.TryParse(denominator, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0)
            return n / d;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

        static double Parse(string number) => double.Parse(number, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^(\d+),(\d+(?:\.\d+)?)(?:,(\d+(?:\.\d+)?))?([NSEW])$")]
    private static partial Regex GpsCoordinate();

    // ExifTool gives an XMP date with colons in the date and a space before the time, even with -n.
    private static string? ExifToolDate(string? text) =>
        text is not null && IsoDate().Match(text) is { Success: true } m ? $"{m.Groups[1].Value.Replace('-', ':')}{(m.Groups[2].Success ? " " + m.Groups[2].Value : "")}" : null;

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})(?:T(.+))?$")]
    private static partial Regex IsoDate();

    private static JsonElement Expected(string file) => ExifTool().Single(r => r.GetProperty("SourceFile").GetString() == file);

    private static List<JsonElement> ExifTool()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, "exiftool.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
