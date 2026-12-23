using Pragmatic.Composition.ControlPlane;
using Pragmatic.ControlPlane;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     A host status that holds back every transition requested from a thread other than the one starting the host,
///     until <see cref="Release"/>. What the start itself does goes through; what a background loop does later waits,
///     so a test sees the state exactly as the start left it.
/// </summary>
internal sealed class ReadyHeldOffTheStartingThread : IHostStatus
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly LocalHostStatus _inner = new();
    private readonly ManualResetEventSlim _released = new();

    /// <summary>The managed thread id of the thread that calls the host's start.</summary>
    public int StartingThread { get; set; }

    public HostState State => _inner.State;

    public string? StateReason => _inner.StateReason;

    public DateTimeOffset StateChangedAt => _inner.StateChangedAt;

    public MigrationStatus? MigrationStatus => _inner.MigrationStatus;

    public void TransitionTo(HostState newState, string? reason = null)
    {
        if (Environment.CurrentManagedThreadId != StartingThread && !_released.Wait(Deadline))
            throw new TimeoutException($"The transition to {newState} was held for {Deadline} off the starting thread.");

        _inner.TransitionTo(newState, reason);
    }

    public void UpdateMigrationProgress(MigrationStatus status) => _inner.UpdateMigrationProgress(status);

    /// <summary>Lets the held transitions through.</summary>
    public void Release() => _released.Set();
}
