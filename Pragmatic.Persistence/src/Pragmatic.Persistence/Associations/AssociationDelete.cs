namespace Pragmatic.Persistence.Associations;

/// <summary>What deleting one side of a link does to the link (<see cref="AssociatesAttribute{TParent, TChild}" />).</summary>
public enum AssociationDelete
{
    /// <summary>The delete is refused while the record has links of the pair.</summary>
    Refuse = 0,

    /// <summary>The links are removed in the same save.</summary>
    Cascade = 1,

    /// <summary>The links stay, and are no longer read: the other side's read leaves out a record it cannot see.</summary>
    Hide = 2,
}
