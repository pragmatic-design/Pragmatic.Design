namespace Pragmatic.Persistence.Connections;

/// <summary>How long, after a successful write, a caller's reads stay on the primary.</summary>
public sealed class ReadYourWritesOptions
{
    /// <summary>
    ///     The window after a caller's last write in which their reads go to the primary, so a page reloaded after a save shows the save.
    ///     Five seconds by default; <see cref="TimeSpan.Zero" /> turns it off. Set it above the replica's usual lag.
    /// </summary>
    public TimeSpan Window
    {
        get;
        set
        {
            Ensure.Ensure.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    } = TimeSpan.FromSeconds(5);
}
