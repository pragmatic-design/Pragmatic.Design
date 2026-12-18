using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Tests.Associations;

/// <summary>A second parent side, whose pair hides its links on a delete.</summary>
public sealed class JudgedProject : IEntity
{
    public Guid PersistenceId { get; } = Guid.NewGuid();
}
