using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.ControlPlane;

namespace Pragmatic.Persistence.Connections;

/// <summary>
///     The health of one database's read connection (#1146): how far behind its primary the replica is. The probe opens the read connection
///     through the unit the repositories use, on whichever engine (EF Core's <c>EfReplicaLag</c>, the Sql engine's <c>SqlReplicaLag</c>, the
///     documents engine's <c>DocReplicaLag</c>), and this reports what it found: healthy up to <see cref="MaxLag" />, degraded beyond it,
///     unhealthy when the read connection does not answer; healthy with the lag reported not measurable on a database that cannot say it.
/// </summary>
/// <param name="database">The database's name as the host declares it, e.g. <c>ShowcaseAppDatabase</c>.</param>
/// <param name="scopes">Where the probe's unit is resolved: each check opens a scope and disposes it, connection included.</param>
/// <param name="probe">Resolves the unit from the scope and asks its read connection.</param>
/// <remarks>
///     A degraded replica still serves reads: what a caller sees is a little older data, which the window after a write
///     (<see cref="ReadYourWritesOptions" />) and <c>[ReadFromPrimary]</c> already cover where it matters. On failure the report names the
///     exception's type, never its message, which can carry the server's address or the user.
/// </remarks>
public sealed class ReplicaLagHealthContributor(
    string database,
    IServiceScopeFactory scopes,
    Func<IServiceProvider, CancellationToken, Task<ReplicaLag>> probe) : IHostHealthContributor
{
    /// <summary>The lag beyond which the replica is reported degraded. Default: 30 seconds.</summary>
    public TimeSpan MaxLag { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long the replica has to answer before it is reported unreachable. Default: 5 seconds.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public string Name { get; } = "Database." + database + ".Read";

    /// <inheritdoc />
    public string? Category => "Database";

    /// <inheritdoc />
    public HealthContributorMode Mode => HealthContributorMode.Pull;

    /// <inheritdoc />
    public async Task<ContributorHealthReport> CheckAsync(CancellationToken ct = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Timeout);
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
                return Report(await probe(scope.ServiceProvider, deadline.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ContributorHealthReport.Unhealthy($"The read connection of '{database}' did not answer within {Timeout.TotalSeconds:0.#} s");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ContributorHealthReport.Unhealthy($"The read connection of '{database}' is unreachable ({ex.GetType().Name})");
        }
    }

    private ContributorHealthReport Report(ReplicaLag lag)
    {
        if (!lag.HasReadConnection)
            return ContributorHealthReport.Healthy($"'{database}' has no read connection set: its reads use the primary");
        if (!lag.Answered)
            return ContributorHealthReport.Unhealthy($"The read connection of '{database}' is unreachable");
        if (lag.NotMeasurableOn is { } on)
            return ContributorHealthReport.Healthy($"The read connection of '{database}' answered; its lag is not measurable on {on}");
        if (lag.Seconds is not { } seconds)
            return ContributorHealthReport.Healthy($"The read connection of '{database}' answered; its replica has replayed nothing yet");

        var data = new Dictionary<string, object> { ["lagSeconds"] = seconds };
        var text = seconds.ToString("0.###", CultureInfo.InvariantCulture);
        return seconds <= MaxLag.TotalSeconds
            ? new ContributorHealthReport { Status = ContributorHealthStatus.Healthy, Message = $"The read connection of '{database}' is {text} s behind", Data = data }
            : ContributorHealthReport.Degraded($"The read connection of '{database}' is {text} s behind, over {MaxLag.TotalSeconds:0.#} s", data);
    }
}
