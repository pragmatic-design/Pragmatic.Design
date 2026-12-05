namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     An entry of a directory <see cref="TiffRewriter" /> writes: one kept as the file has it, its field copied and its
///     value left where it lies; a new value; or a pointer to another directory of the rewrite.
/// </summary>
internal sealed class TiffFieldPlan
{
    private TiffFieldPlan(ushort tag, ushort type, uint count)
    {
        Tag = tag;
        Type = type;
        Count = count;
    }

    public ushort Tag { get; }

    public ushort Type { get; }

    public uint Count { get; }

    /// <summary>The old entry a kept field copies, its 4-byte field as it was.</summary>
    public TiffField? Source { get; private init; }

    /// <summary>A new value, in the file's byte order.</summary>
    public byte[]? Value { get; private init; }

    /// <summary>The directory a pointer names.</summary>
    public TiffDirectoryPlan? Points { get; private init; }

    /// <summary>Where a new value longer than the field is written.</summary>
    public long ValueAt { get; set; }

    public static TiffFieldPlan Kept(TiffField field) => new(field.Tag, field.Type, field.Count) { Source = field };

    public static TiffFieldPlan New(ushort tag, ushort type, uint count, byte[] value) => new(tag, type, count) { Value = value };

    public static TiffFieldPlan Pointer(ushort tag, TiffDirectoryPlan target) => new(tag, 4, 1) { Points = target };
}
