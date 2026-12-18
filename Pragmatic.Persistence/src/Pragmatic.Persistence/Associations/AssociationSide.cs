namespace Pragmatic.Persistence.Associations;

/// <summary>A side of a link (<see cref="IAssociation" />).</summary>
public enum AssociationSide
{
    /// <summary>The parent: <see cref="IAssociation.ParentType" /> and <see cref="IAssociation.ParentId" />.</summary>
    Parent = 0,

    /// <summary>The child: <see cref="IAssociation.ChildType" /> and <see cref="IAssociation.ChildId" />.</summary>
    Child = 1,
}
