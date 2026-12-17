namespace Pragmatic.Persistence.Freezing;

/// <summary>What a save does to a row, as the freeze judges it.</summary>
public enum FrozenWriteKind
{
    /// <summary>The row is inserted.</summary>
    Added,

    /// <summary>Some of the row's columns change; a soft delete is one.</summary>
    Modified,

    /// <summary>The row is removed.</summary>
    Deleted,
}
