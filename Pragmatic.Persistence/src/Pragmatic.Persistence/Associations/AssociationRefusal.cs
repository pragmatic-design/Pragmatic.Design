namespace Pragmatic.Persistence.Associations;

/// <summary>Why a save refused a link, or a delete (<see cref="AssociationError" />).</summary>
public enum AssociationRefusal
{
    /// <summary>The link's two types are not a pair the entity declares.</summary>
    PairNotDeclared = 0,

    /// <summary>A side's record does not exist, is deleted, or the caller cannot see it.</summary>
    RecordNotFound = 1,

    /// <summary>A side's record is frozen.</summary>
    RecordFrozen = 2,

    /// <summary>Another link of the same records and role overlaps the link's period.</summary>
    Overlapping = 3,

    /// <summary>A deleted record still has links of a pair that refuses the delete.</summary>
    StillLinked = 4,
}
