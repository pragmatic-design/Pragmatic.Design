namespace Pragmatic.Persistence.Connections;

/// <summary>
///     The purpose the connections opened in this async flow are for. A declared query and a read endpoint ask for <see cref="Read" />; a
///     mutation, an action and a read asked of the primary pin <see cref="Primary" />, and a read asked inside a pinned flow stays on the
///     primary, so the reads inside a write see what the write has done.
/// </summary>
/// <remarks>
///     <para>
///         Ambient rather than a scoped service, for the reason <c>Activity.Current</c> is: the code that knows a read is a read (the generated
///         query, the generated endpoint) and the code that opens the connection (an EF Core interceptor, the Sql engine's session) never meet,
///         and a scoped service would be one more thing every host must register for a feature most hosts do not use. Nothing is read from it
///         unless a database declares a read connection.
///     </para>
///     <para>
///         ⚠️ Nothing routed is the primary: the default is <see cref="ConnectionPurpose.Write" />. A read is sent to the read connection only
///         where it is known to be one, never because nobody said otherwise.
///     </para>
/// </remarks>
public static class ConnectionRouting
{
    private static readonly AsyncLocal<ConnectionRoute?> Ambient = new();

    /// <summary>The purpose in force: <see cref="ConnectionPurpose.Write" /> when nothing asked for another.</summary>
    public static ConnectionPurpose Purpose => Ambient.Value?.Purpose ?? ConnectionPurpose.Write;

    /// <summary>Reads on the read connection until disposed; inside a write, or a read asked of the primary, nothing changes.</summary>
    public static ConnectionRouteScope Read()
    {
        var previous = Ambient.Value;
        if (previous is { Pinned: true })
            return new ConnectionRouteScope(previous, changed: false);

        Ambient.Value = new ConnectionRoute(ConnectionPurpose.Read, Pinned: false);
        return new ConnectionRouteScope(previous, changed: true);
    }

    /// <summary>Everything on the primary until disposed, a read asked inside included: a write, or a read that must see the latest write.</summary>
    public static ConnectionRouteScope Primary()
    {
        var previous = Ambient.Value;
        Ambient.Value = new ConnectionRoute(ConnectionPurpose.Write, Pinned: true);
        return new ConnectionRouteScope(previous, changed: true);
    }

    /// <summary>The scope of a read: on the primary when <paramref name="primary" />, otherwise on the read connection.</summary>
    public static ConnectionRouteScope ForRead(bool primary) => primary ? Primary() : Read();

    /// <summary>
    ///     Whether a read must go to the primary although it could go to the read connection: the caller wrote within the
    ///     <see cref="ReadYourWritesOptions.Window" /> (<see cref="ReadYourWrites" />). False when the host registered no window, which it does
    ///     only for a database with a read connection.
    /// </summary>
    /// <remarks>
    ///     ⚠️ It answers and does not route. An ambient value set inside an async method is put back when the method returns, so a scope opened
    ///     here would be gone by the time the caller read: the caller opens it with <see cref="ForRead" />.
    /// </remarks>
    public static ValueTask<bool> MustReadPrimaryAsync(IServiceProvider services, CancellationToken ct = default)
        => services.GetService(typeof(ReadYourWrites)) is ReadYourWrites window
            ? window.WroteRecentlyAsync(TenantOf(services), UserOf(services), ct)
            : ValueTask.FromResult(false);

    /// <summary>Marks the caller as having written, so their reads stay on the primary for the window; nothing when no window is registered.</summary>
    public static ValueTask WrittenAsync(IServiceProvider services, CancellationToken ct = default)
        => services.GetService(typeof(ReadYourWrites)) is ReadYourWrites window
            ? window.MarkWrittenAsync(TenantOf(services), UserOf(services), ct)
            : ValueTask.CompletedTask;

    internal static void Restore(ConnectionRoute? previous) => Ambient.Value = previous;

    private static string? TenantOf(IServiceProvider services)
        => services.GetService(typeof(global::Pragmatic.MultiTenancy.ITenantContext)) is global::Pragmatic.MultiTenancy.ITenantContext tenant ? tenant.TenantId : null;

    private static string? UserOf(IServiceProvider services)
        => services.GetService(typeof(global::Pragmatic.Identity.ICurrentUser)) is global::Pragmatic.Identity.ICurrentUser user ? user.Id : null;
}
