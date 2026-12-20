namespace Pragmatic.Persistence.EFCore.Connections;

/// <summary>
///     The configuration keys of each database that declares a read connection: its primary's and its read connection's. Recorded when the host
///     registers its services, read when the first context opens a connection (<see cref="ReadConnections" />).
/// </summary>
/// <remarks>
///     ⚠️ Keys, not values. The values are read from the host's final configuration, which a test host or a later configuration source may still
///     change after the services are registered; EF Core reads the primary's value lazily for the same reason, and a map built from earlier values
///     would hold a primary no context ever opens.
/// </remarks>
public sealed class ReadConnectionKeys
{
    private readonly List<(string Primary, string Read)> _keys = [];

    /// <summary>The pairs declared, in the order they were.</summary>
    public IReadOnlyList<(string Primary, string Read)> Pairs => _keys;

    internal void Add(string primaryKey, string readKey) => _keys.Add((primaryKey, readKey));
}
