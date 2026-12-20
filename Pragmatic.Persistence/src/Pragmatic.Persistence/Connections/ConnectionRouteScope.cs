namespace Pragmatic.Persistence.Connections;

/// <summary>A purpose put in force by <see cref="ConnectionRouting" />: disposing it puts back the one before.</summary>
public readonly struct ConnectionRouteScope : IDisposable
{
    private readonly ConnectionRoute? _previous;
    private readonly bool _changed;

    internal ConnectionRouteScope(ConnectionRoute? previous, bool changed)
    {
        _previous = previous;
        _changed = changed;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_changed)
            ConnectionRouting.Restore(_previous);
    }
}
