using Pragmatic.Persistence.Associations;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Tests.Associations;

/// <summary>The association entity, written as the generator writes one.</summary>
public sealed class JudgedLink : IEntity, IAssociation
{
    public Guid PersistenceId { get; } = Guid.NewGuid();

    public string ParentType { get; set; } = "";

    public Guid ParentId { get; set; }

    public string ChildType { get; set; } = "";

    public Guid ChildId { get; set; }

    public object? AssociationRole => null;
}
