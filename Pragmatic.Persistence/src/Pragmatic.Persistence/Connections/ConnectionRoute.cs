namespace Pragmatic.Persistence.Connections;

/// <summary>The purpose in force in one async flow, and whether it is pinned to the primary (a write, or a read asked of the primary).</summary>
internal sealed record ConnectionRoute(ConnectionPurpose Purpose, bool Pinned);
