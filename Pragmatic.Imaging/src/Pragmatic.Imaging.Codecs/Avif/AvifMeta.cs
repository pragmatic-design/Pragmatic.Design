namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     The <c>meta</c> box of a HEIF file (ISO/IEC 23008-12, 9) as stored: the handler, the primary item, every item's
///     type and location, the item properties and which items they belong to, and the references between items. Nothing
///     here is checked against the rest of the file: the bytes after the box may not have been given.
/// </summary>
internal sealed class AvifMeta
{
    private const uint Hdlr = 0x68646C72, Pitm = 0x7069746D, Iloc = 0x696C6F63, Iinf = 0x69696E66, Infe = 0x696E6665,
        Iref = 0x69726566, Iprp = 0x69707270, Ipco = 0x6970636F, Ipma = 0x69706D61, Idat = 0x69646174, Pict = 0x70696374,
        Mime = 0x6D696D65;

    private AvifMeta()
    {
    }

    public uint? PrimaryId { get; private set; }

    public List<(uint Id, uint Type, string ContentType)> Infos { get; } = [];

    public List<Location> Locations { get; } = [];

    /// <summary>The property boxes of <c>ipco</c>, in order: an association's index 1 is the first.</summary>
    public List<IsoBox> Properties { get; } = [];

    public List<(uint Item, int Index, bool Essential)> Associations { get; } = [];

    public List<AvifReference> References { get; } = [];

    /// <summary>The payload of the <c>idat</c> box, where an item built with construction method 1 is; (0, 0) when none.</summary>
    public (int Offset, int Length) ItemData { get; private set; }

    /// <summary>The properties associated with <paramref name="item" />, in the order <c>ipma</c> gives them.</summary>
    public IEnumerable<IsoBox> PropertiesOf(uint item)
    {
        foreach (var (owner, index, _) in Associations)
        {
            if (owner == item && index > 0)
                yield return Properties[index - 1];
        }
    }

    public static AvifMeta Read(ReadOnlySpan<byte> data, IsoBox box)
    {
        var meta = new AvifMeta();
        var header = new IsoReader(data, box.Payload, box.End);
        header.FullBox();
        var handled = false;
        for (var position = header.Position; position < box.End;)
        {
            var child = IsoBox.At(data, position, box.End);
            switch (child.Type)
            {
                case Hdlr:
                    handled = Handler(data, child);
                    break;
                case Pitm:
                    meta.PrimaryId ??= PrimaryItem(data, child);
                    break;
                case Iloc:
                    meta.ReadLocations(data, child);
                    break;
                case Iinf:
                    meta.ReadInfos(data, child);
                    break;
                case Iref:
                    meta.ReadReferences(data, child);
                    break;
                case Iprp:
                    meta.ReadProperties(data, child);
                    break;
                case Idat:
                    meta.ItemData = (child.Payload, child.Length);
                    break;
            }

            position = child.End;
        }

        if (!handled)
            throw new ImageDecodeException("AVIF: the meta box has no 'pict' handler; it does not describe an image.");
        return meta;
    }

    private static bool Handler(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        reader.FullBox();
        reader.U32(); // pre_defined
        return reader.U32() == Pict;
    }

    private static uint PrimaryItem(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, _) = reader.FullBox();
        return version == 0 ? reader.U16() : reader.U32();
    }

    private void ReadLocations(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, _) = reader.FullBox();
        if (version > 2)
            throw new ImageDecodeException($"AVIF: an iloc box of version {version}; the reader knows 0 to 2.");
        var sizes = reader.U8();
        var offsetSize = sizes >> 4;
        var lengthSize = sizes & 0x0F;
        var more = reader.U8();
        var baseOffsetSize = more >> 4;
        var indexSize = version > 0 ? more & 0x0F : 0;
        var count = version < 2 ? reader.U16() : reader.U32();
        for (var i = 0u; i < count; i++)
        {
            var id = version < 2 ? reader.U16() : reader.U32();
            var construction = version > 0 ? reader.U16() & 0x0F : 0;
            var dataReference = reader.U16();
            var baseOffset = reader.Sized(baseOffsetSize);
            var extentCount = reader.U16();
            // An extent of no bytes at all would let a 65,535 count cost nothing to declare and a loop to walk.
            var extentBytes = indexSize + offsetSize + lengthSize;
            if (extentBytes == 0 && extentCount > 1)
                throw new ImageDecodeException("AVIF: an item declares several extents in fields of no bytes.");
            if (extentBytes * extentCount > reader.Remaining)
                throw new ImageDecodeException("AVIF: an item declares more extents than its box holds.");
            var extents = new (ulong Offset, ulong Length)[extentCount];
            for (var e = 0; e < extentCount; e++)
            {
                reader.Sized(indexSize);
                var offset = reader.Sized(offsetSize);
                extents[e] = (baseOffset + offset, reader.Sized(lengthSize));
            }

            Locations.Add(new Location(id, construction, dataReference, extents));
        }
    }

    private void ReadInfos(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, _) = reader.FullBox();
        // The entry count is not trusted: the infe boxes that follow are what there is.
        if (version == 0)
            reader.U16();
        else
            reader.U32();
        for (var position = reader.Position; position < box.End;)
        {
            var child = IsoBox.At(data, position, box.End);
            if (child.Type == Infe)
                ReadInfo(data, child);
            position = child.End;
        }
    }

    private void ReadInfo(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, _) = reader.FullBox();
        // Versions 0 and 1 have no item type: no AVIF writer uses them, and an item of no type is no image.
        if (version < 2)
            return;
        var id = version == 2 ? reader.U16() : reader.U32();
        reader.U16(); // item_protection_index
        var type = reader.U32();
        reader.Text(); // item_name
        var contentType = type == Mime && reader.Remaining > 0 ? reader.Text() : "";
        Infos.Add((id, type, contentType));
    }

    private void ReadReferences(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, _) = reader.FullBox();
        for (var position = reader.Position; position < box.End;)
        {
            var child = IsoBox.At(data, position, box.End);
            var entry = new IsoReader(data, child.Payload, child.End);
            var from = version == 0 ? entry.U16() : entry.U32();
            var count = entry.U16();
            var to = new uint[Math.Min(count, entry.Remaining / (version == 0 ? 2 : 4))];
            if (to.Length < count)
                throw new ImageDecodeException("AVIF: an item reference lists more items than its box holds.");
            for (var i = 0; i < to.Length; i++)
                to[i] = version == 0 ? entry.U16() : entry.U32();
            References.Add(new AvifReference(IsoBox.Name(child.Type), from, to));
            position = child.End;
        }
    }

    private void ReadProperties(ReadOnlySpan<byte> data, IsoBox box)
    {
        for (var position = box.Payload; position < box.End;)
        {
            var child = IsoBox.At(data, position, box.End);
            if (child.Type == Ipco)
            {
                for (var at = child.Payload; at < child.End;)
                {
                    var property = IsoBox.At(data, at, child.End);
                    Properties.Add(property);
                    at = property.End;
                }
            }
            else if (child.Type == Ipma)
            {
                ReadAssociations(data, child);
            }

            position = child.End;
        }

        foreach (var (_, index, _) in Associations)
        {
            if (index > Properties.Count)
                throw new ImageDecodeException($"AVIF: an item is associated with property {index}; there are {Properties.Count}.");
        }
    }

    private void ReadAssociations(ReadOnlySpan<byte> data, IsoBox box)
    {
        var reader = new IsoReader(data, box.Payload, box.End);
        var (version, flags) = reader.FullBox();
        var wide = (flags & 1) != 0;
        var count = reader.U32();
        for (var i = 0u; i < count; i++)
        {
            var item = version < 1 ? reader.U16() : reader.U32();
            var associations = reader.U8();
            for (var a = 0; a < associations; a++)
            {
                int value = wide ? reader.U16() : reader.U8();
                var essentialBit = wide ? 0x8000 : 0x80;
                Associations.Add((item, value & (essentialBit - 1), (value & essentialBit) != 0));
            }
        }
    }

    /// <summary>An item's location as <c>iloc</c> stores it, before it is resolved against the file.</summary>
    internal sealed record Location(uint Id, int Construction, int DataReference, (ulong Offset, ulong Length)[] Extents);
}
