using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Tests.Associations;

/// <summary>A parent side that can be frozen.</summary>
public sealed class JudgedCustomer : IEntity, IFreezable
{
    public Guid PersistenceId { get; } = Guid.NewGuid();

    public bool IsFrozen { get; set; }

    public DateTimeOffset? FrozenAt { get; set; }

    public string? FrozenBy { get; set; }
}
