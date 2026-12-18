using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Tests.Associations;

/// <summary>The child side of both pairs.</summary>
public sealed class JudgedFile : IEntity
{
    public Guid PersistenceId { get; } = Guid.NewGuid();
}
