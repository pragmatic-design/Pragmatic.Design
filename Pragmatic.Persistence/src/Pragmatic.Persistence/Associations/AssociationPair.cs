using System.Diagnostics.CodeAnalysis;

namespace Pragmatic.Persistence.Associations;

/// <summary>One pair an association entity declares (<see cref="AssociatesAttribute{TParent, TChild}" />), as the generated module start registers it.</summary>
/// <param name="ParentName">The name the parent's type is stored under.</param>
/// <param name="ParentType">The parent's entity type.</param>
/// <param name="ChildName">The name the child's type is stored under.</param>
/// <param name="ChildType">The child's entity type.</param>
/// <param name="OnParentDeleted">What deleting the parent does to the links of the pair.</param>
/// <param name="OnChildDeleted">What deleting the child does to the links of the pair.</param>
public sealed record AssociationPair(
    string ParentName,
    [property: DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type ParentType,
    string ChildName,
    [property: DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type ChildType,
    AssociationDelete OnParentDeleted,
    AssociationDelete OnChildDeleted)
{
    /// <summary>Reads a parent by key under the caller's filters, from the request's services (<see cref="AssociationListing" />).</summary>
    public Func<IServiceProvider, Guid, CancellationToken, Task<object?>>? ReadParent { get; init; }

    /// <summary>Reads a child by key under the caller's filters, from the request's services (<see cref="AssociationListing" />).</summary>
    public Func<IServiceProvider, Guid, CancellationToken, Task<object?>>? ReadChild { get; init; }

    /// <summary>The reader of the side's records; null when the pair was registered without one.</summary>
    public Func<IServiceProvider, Guid, CancellationToken, Task<object?>>? ReaderOf(AssociationSide side) => side == AssociationSide.Parent ? ReadParent : ReadChild;

    /// <summary>The name of the side's type.</summary>
    public string NameOf(AssociationSide side) => side == AssociationSide.Parent ? ParentName : ChildName;

    /// <summary>The side's entity type.</summary>
    [return: DynamicallyAccessedMembers(IAssociationStore.EntityMembers)]
    public Type TypeOf(AssociationSide side) => side == AssociationSide.Parent ? ParentType : ChildType;

    /// <summary>What deleting the side's record does to the links of the pair.</summary>
    public AssociationDelete OnDeleted(AssociationSide side) => side == AssociationSide.Parent ? OnParentDeleted : OnChildDeleted;
}
