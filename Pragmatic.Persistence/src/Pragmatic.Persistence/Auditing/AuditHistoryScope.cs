namespace Pragmatic.Persistence.Auditing;

/// <summary>
///     Marks the work inside it as an erasure, so the history of an <c>[Audited]</c> entity records its personal members' change as redacted
///     rather than with the values the erasure removes.
/// </summary>
/// <remarks>
///     The generated erasure step of an <c>[Audited]</c> entity saves inside it: the save that blanks a subject's data is itself a write the history
///     records, and recording the values it removes would leave in the trail what the erasure took out of the row.
/// </remarks>
public static class AuditHistoryScope
{
    private static readonly AsyncLocal<bool> ErasingFlag = new();

    /// <summary>Whether the current asynchronous flow is an erasure.</summary>
    public static bool IsErasing => ErasingFlag.Value;

    /// <summary>Marks the flow as an erasure until the returned value is disposed; restores the previous state, so nesting behaves.</summary>
    public static Erasure Erasing()
    {
        var previous = ErasingFlag.Value;
        ErasingFlag.Value = true;
        return new Erasure(previous);
    }

    /// <summary>Restores what <see cref="Erasing" /> changed.</summary>
    public readonly struct Erasure(bool previous) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => ErasingFlag.Value = previous;
    }
}
