namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Reads the ISOBMFF container of an AVIF still image (AV1 Image File Format 1.1, on HEIF, ISO/IEC 23008-12): the
///     <c>ftyp</c> box, then the <c>meta</c> box that names the primary item, says where its AV1 payload is and lists
///     its properties. An image sequence, a <c>moov</c> box with no <c>meta</c> beside it, is refused. Every field is
///     checked against the box that holds it and every item against the file, and a damaged or hostile file is refused
///     with an <see cref="ImageDecodeException" />.
/// </summary>
internal static class AvifContainer
{
    private const uint Ftyp = 0x66747970, Meta = 0x6D657461, Moov = 0x6D6F6F76, Ispe = 0x69737065, Av1C = 0x61763143,
        Pixi = 0x70697869, Colr = 0x636F6C72, Nclx = 0x6E636C78, RIcc = 0x72494343, Prof = 0x70726F66, Clap = 0x636C6170,
        Irot = 0x69726F74, Imir = 0x696D6972, AuxC = 0x61757843;

    private const string AlphaUrn = "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha", HevcAlphaUrn = "urn:mpeg:hevc:2015:auxid:1";

    private static ReadOnlySpan<byte> AvifBrand => "avif"u8;

    private static ReadOnlySpan<byte> SequenceBrand => "avis"u8;

    /// <summary>
    ///     Whether the file starts with an <c>ftyp</c> box naming the AVIF brand, <c>avif</c> or <c>avis</c>, as its major
    ///     brand or a compatible one. A HEIC image, the same container around HEVC, is not one.
    /// </summary>
    public static bool IsAvif(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16 || !data.Slice(4, 4).SequenceEqual("ftyp"u8))
            return false;
        var size = (int)Math.Min(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data), (uint)data.Length);
        if (IsBrand(data.Slice(8, 4)))
            return true;
        // major brand (4), minor version (4), then compatible brands of four bytes each.
        for (var at = 16; at + 4 <= size; at += 4)
        {
            if (IsBrand(data.Slice(at, 4)))
                return true;
        }

        return false;
    }

    /// <summary>The primary image's size, from <c>ispe</c>: the bytes may be the start of the file, as far as its <c>meta</c> box.</summary>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> data)
    {
        var meta = FindMeta(data);
        return Size(data, meta, Primary(meta));
    }

    /// <summary>The primary image and every item, with the AV1 payload's extents checked against the file.</summary>
    public static AvifImage Read(ReadOnlySpan<byte> data)
    {
        var meta = FindMeta(data);
        var primaryId = Primary(meta);
        var (width, height) = Size(data, meta, primaryId);
        var items = Items(data, meta);

        var primary = items.Find(i => i.Id == primaryId)
            ?? throw new ImageDecodeException($"AVIF: the primary item {primaryId} has no entry in iinf.");
        if (primary.Type != "av01")
            throw new ImageDecodeException($"AVIF: the primary item is of type '{primary.Type}'; the reader takes an 'av01' image.");
        if (primary.Extents.Length == 0)
            throw new ImageDecodeException("AVIF: the primary item has no data.");

        Av1Configuration? configuration = null;
        int? pixiDepth = null;
        var colour = AvifColour.Unspecified;
        foreach (var property in meta.PropertiesOf(primaryId))
        {
            if (property.Type == Av1C)
                configuration ??= Av1Configuration.Read(data.Slice(property.Payload, property.Length));
            else if (property.Type == Pixi)
                pixiDepth ??= PixiDepth(data, property);
            else if (property.Type == Colr)
                colour = Colour(data, property, colour);
        }

        if (configuration is null)
            throw new ImageDecodeException("AVIF: the primary item has no av1C property.");
        var alpha = AlphaOf(data, meta, items, primaryId);
        var premultiplied = alpha is not null && Refers(meta, "prem", primaryId, alpha.Id);
        return new AvifImage(
            width, height, configuration, pixiDepth ?? configuration.BitDepth, colour, primary, items, meta.References,
            Transform(data, meta, primaryId), alpha, premultiplied);
    }

    // The alpha plane as libavif's avifDecoderFindAlphaItem finds it: the first av01 item, in the order iinf lists them,
    // that an auxl reference makes auxiliary to the primary one and whose auxC names alpha, in AVIF's URN or in the HEVC
    // one older writers used.
    private static AvifItem? AlphaOf(ReadOnlySpan<byte> data, AvifMeta meta, List<AvifItem> items, uint primary)
    {
        foreach (var item in items)
        {
            if (item.Type != "av01" || item.Id == primary || !Refers(meta, "auxl", item.Id, primary))
                continue;
            foreach (var property in meta.PropertiesOf(item.Id))
            {
                if (property.Type != AuxC)
                    continue;
                var reader = new IsoReader(data, property.Payload, property.End);
                reader.FullBox();
                var type = reader.Text();
                if (type is AlphaUrn or HevcAlphaUrn)
                    return item.Extents.Length > 0 ? item : throw new ImageDecodeException("AVIF: the alpha item has no data.");
                break;
            }
        }

        return null;
    }

    // Whether an iref reference of type says that item from refers to item to. A loop, not a query: it runs on every
    // decode, and a lambda capturing the items would allocate each time.
    private static bool Refers(AvifMeta meta, string type, uint from, uint to)
    {
        foreach (var reference in meta.References)
        {
            if (reference.Type == type && reference.From == from && Array.IndexOf(reference.To, to) >= 0)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     The metadata item of <paramref name="type" /> (and <paramref name="contentType" />, for a <c>mime</c> item) that
    ///     describes the primary image, a <c>cdsc</c> reference saying so; else the first of that type, as ExifTool reads it.
    ///     Null when there is none. The primary image itself is not read, so the metadata of any AVIF is found.
    /// </summary>
    public static AvifItem? MetadataItem(ReadOnlySpan<byte> data, string type, string contentType = "")
    {
        var meta = FindMeta(data);
        var items = Items(data, meta);
        var candidates = items.FindAll(i => i.Type == type && i.ContentType == contentType && i.Extents.Length > 0);
        var byId = candidates.ToDictionary(i => i.Id);
        if (meta.PrimaryId is { } primary)
        {
            foreach (var reference in meta.References)
            {
                if (reference.Type == "cdsc" && byId.TryGetValue(reference.From, out var described) && reference.To.Contains(primary))
                    return described;
            }
        }

        return candidates.Count > 0 ? candidates[0] : null;
    }

    private static List<AvifItem> Items(ReadOnlySpan<byte> data, AvifMeta meta)
    {
        // The first entry of an ID wins, as the first location of one does. Both are counted by the file, so neither is
        // looked up by a scan.
        var locations = new Dictionary<uint, AvifMeta.Location>();
        foreach (var location in meta.Locations)
            locations.TryAdd(location.Id, location);
        var seen = new HashSet<uint>();
        var items = new List<AvifItem>();
        foreach (var (id, type, contentType) in meta.Infos)
        {
            if (!seen.Add(id))
                continue;
            var extents = locations.TryGetValue(id, out var location) ? Resolve(data, meta, location) : [];
            items.Add(new AvifItem(id, IsoBox.Name(type), contentType, extents));
        }

        return items;
    }

    private static bool IsBrand(ReadOnlySpan<byte> brand) => brand.SequenceEqual(AvifBrand) || brand.SequenceEqual(SequenceBrand);

    private static AvifMeta FindMeta(ReadOnlySpan<byte> data)
    {
        if (!IsAvif(data))
            throw new ImageDecodeException("AVIF: the file does not start with an ftyp box naming the avif brand.");
        var sequence = false;
        for (var position = 0; position < data.Length;)
        {
            var box = IsoBox.At(data, position, data.Length);
            if (position == 0 && box.Type != Ftyp)
                throw new ImageDecodeException("AVIF: the first box is not ftyp.");
            if (box.Type == Meta)
                return AvifMeta.Read(data, box);
            sequence |= box.Type == Moov;
            position = box.End;
        }

        throw new ImageDecodeException(sequence
            ? "AVIF: an image sequence (a moov box and no meta box) is not read."
            : "AVIF: the file ends before a meta box.");
    }

    private static uint Primary(AvifMeta meta) =>
        meta.PrimaryId ?? throw new ImageDecodeException("AVIF: the meta box names no primary item (pitm).");

    private static (int Width, int Height) Size(ReadOnlySpan<byte> data, AvifMeta meta, uint primary)
    {
        foreach (var property in meta.PropertiesOf(primary))
        {
            if (property.Type != Ispe)
                continue;
            var reader = new IsoReader(data, property.Payload, property.End);
            reader.FullBox();
            var width = reader.U32();
            var height = reader.U32();
            if (width == 0 || height == 0)
                throw new ImageDecodeException("AVIF: the primary image's ispe gives no pixels.");
            if (width > int.MaxValue || height > int.MaxValue)
                throw new ImageDecodeException($"AVIF: the primary image's ispe gives {width} x {height}.");
            return ((int)width, (int)height);
        }

        throw new ImageDecodeException("AVIF: the primary item has no ispe property.");
    }

    // The item's extents as file ranges: in the file itself (construction 0) or in the idat box (1). Built from other
    // items (2) or in another file (a data reference) is refused.
    private static (int Offset, int Length)[] Resolve(ReadOnlySpan<byte> data, AvifMeta meta, AvifMeta.Location location)
    {
        if (location.DataReference != 0)
            throw new ImageDecodeException($"AVIF: item {location.Id} is in another file.");
        var (start, end) = location.Construction switch
        {
            0 => (0L, (long)data.Length),
            1 => ((long)meta.ItemData.Offset, (long)meta.ItemData.Offset + meta.ItemData.Length),
            _ => throw new ImageDecodeException($"AVIF: item {location.Id} is built with construction method {location.Construction}; the reader takes 0 and 1."),
        };
        var extents = new (int Offset, int Length)[location.Extents.Length];
        var total = 0L;
        for (var e = 0; e < extents.Length; e++)
        {
            var (offset, length) = location.Extents[e];
            var available = (ulong)(end - start);
            if (offset > available)
                throw new ImageDecodeException($"AVIF: item {location.Id} starts past the end of the file.");
            // A length of 0 runs to the end of the source.
            var actual = length == 0 ? available - offset : length;
            if (actual > available - offset)
                throw new ImageDecodeException($"AVIF: item {location.Id} runs past the end of the file.");
            total += (long)actual;
            // Extents may overlap; their total, which a copy of the item allocates, may not exceed the file.
            if (total > data.Length)
                throw new ImageDecodeException($"AVIF: item {location.Id} declares more data than the file holds.");
            extents[e] = ((int)(start + (long)offset), (int)actual);
        }

        return extents;
    }

    private static int PixiDepth(ReadOnlySpan<byte> data, IsoBox property)
    {
        var reader = new IsoReader(data, property.Payload, property.End);
        reader.FullBox();
        var channels = reader.U8();
        if (channels == 0)
            throw new ImageDecodeException("AVIF: the pixi property lists no channel.");
        return reader.U8();
    }

    // The transformative properties, the first of each kind winning as libavif's avifPropertyArrayFind takes it. irot
    // keeps the low two bits of its byte, imir the low bit; clap is eight 32-bit fields, read as signed the way libavif
    // casts them.
    private static AvifTransform Transform(ReadOnlySpan<byte> data, AvifMeta meta, uint primary)
    {
        AvifCleanAperture? clap = null;
        int? rotation = null, mirror = null;
        foreach (var property in meta.PropertiesOf(primary))
        {
            var reader = new IsoReader(data, property.Payload, property.End);
            if (property.Type == Irot)
                rotation ??= reader.U8() & 3;
            else if (property.Type == Imir)
                mirror ??= reader.U8() & 1;
            else if (property.Type == Clap && clap is null)
            {
                // Arguments are evaluated left to right, so the fields are read in their order.
                clap = new AvifCleanAperture(
                    (int)reader.U32(), (int)reader.U32(), (int)reader.U32(), (int)reader.U32(), (int)reader.U32(),
                    (int)reader.U32(), (int)reader.U32(), (int)reader.U32());
            }
        }

        return clap is null && rotation is null or 0 && mirror is null ? AvifTransform.None : new AvifTransform(clap, rotation ?? 0, mirror);
    }

    private static AvifColour Colour(ReadOnlySpan<byte> data, IsoBox property, AvifColour so)
    {
        var reader = new IsoReader(data, property.Payload, property.End);
        var type = reader.U32();
        if (type == Nclx && !so.HasCodePoints)
        {
            var primaries = reader.U16();
            var transfer = reader.U16();
            var matrix = reader.U16();
            var fullRange = (reader.U8() & 0x80) != 0;
            return so with { Primaries = primaries, Transfer = transfer, Matrix = matrix, FullRange = fullRange, HasCodePoints = true };
        }

        if ((type == RIcc || type == Prof) && so.IccProfile is null)
            return so with { IccProfile = reader.Rest().ToArray() };
        return so;
    }
}
