namespace Pragmatic.Persistence.Associations;

/// <summary>What a save does to a row, as <see cref="AssociationWriteJudge" /> reads it.</summary>
public enum AssociationWriteKind
{
    /// <summary>The row is inserted.</summary>
    Added = 0,

    /// <summary>The row is changed and stays.</summary>
    Modified = 1,

    /// <summary>The row leaves: removed, or soft-deleted by this save. A purge of a row already soft-deleted is not one.</summary>
    Removed = 2,
}
