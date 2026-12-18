namespace Pragmatic.Persistence.Associations;

/// <summary>
///     A link between two records of the pairs an entity declares with <see cref="AssociatesAttribute{TParent, TChild}" />. The generator implements
///     it on the entity: the members are columns.
/// </summary>
public interface IAssociation
{
    /// <summary>The parent record's type, by its name.</summary>
    string ParentType { get; set; }

    /// <summary>The parent record's key.</summary>
    Guid ParentId { get; set; }

    /// <summary>The child record's type, by its name.</summary>
    string ChildType { get; set; }

    /// <summary>The child record's key.</summary>
    Guid ChildId { get; set; }

    /// <summary>The value of the member marked <see cref="AssociationRoleAttribute" />; null when the entity has none.</summary>
    object? AssociationRole { get; }
}
