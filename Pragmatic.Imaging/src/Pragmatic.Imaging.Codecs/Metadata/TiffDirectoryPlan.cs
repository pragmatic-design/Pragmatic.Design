namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     A directory as <see cref="TiffRewriter" /> will leave it: its fields, which of the old table's it keeps, whether it is
///     written again after the end of the file, and where it lies.
/// </summary>
internal sealed class TiffDirectoryPlan(TiffTable? old)
{
    /// <summary>The table the file has now, or null for a directory the rewrite adds.</summary>
    public TiffTable? Old { get; } = old;

    public List<TiffFieldPlan> Fields { get; } = [];

    /// <summary>The fields of <see cref="Old" /> that stay as they are.</summary>
    public HashSet<TiffField> Kept { get; } = new(ReferenceEqualityComparer.Instance);

    public bool Rewrite { get; set; }

    public long Location { get; set; }
}
