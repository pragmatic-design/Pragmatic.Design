namespace Pragmatic.Persistence.Associations;

/// <summary>
///     Declares a pair an association entity may link: a <typeparamref name="TParent" /> to a <typeparamref name="TChild" />. Repeat it for every
///     pair; the set is closed, and a link of any other pair is refused when it is saved.
/// </summary>
/// <remarks>
///     <para>
///         The generator adds the link's columns to the entity (<see cref="IAssociation" />: each side's type and key) and checks every write on
///         every engine: the pair is declared, both records exist and the caller can see them, neither is frozen, and, when the entity is an
///         <c>ITemporalRelation</c>, no other link of the same records and role overlaps its period. A side is named by its type's name.
///     </para>
///     <para>
///         What happens to the links when one side is deleted is declared per pair and per side: refused by default, while the record has links.
///     </para>
/// </remarks>
/// <typeparam name="TParent">The entity on the parent side.</typeparam>
/// <typeparam name="TChild">The entity on the child side.</typeparam>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class AssociatesAttribute<TParent, TChild> : Attribute
    where TParent : class
    where TChild : class
{
    /// <summary>What deleting the parent record does to its links of this pair. <see cref="AssociationDelete.Refuse" /> by default.</summary>
    public AssociationDelete OnParentDeleted { get; set; }

    /// <summary>What deleting the child record does to its links of this pair. <see cref="AssociationDelete.Refuse" /> by default.</summary>
    public AssociationDelete OnChildDeleted { get; set; }
}
