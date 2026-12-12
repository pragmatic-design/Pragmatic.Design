using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.ControlPlane;

namespace Pragmatic.Composition.ControlPlane;

/// <summary>
///     The health of one database the host composes: whether it answers, through the same unit the repositories use. The host
///     generates one per database, with the probe of the engine that persists it (an EF Core context's <c>CanConnectAsync</c>, a
///     Sql or documents session's <c>PingAsync</c>), so no application writes this check.
/// </summary>
/// <param name="database">The database's name as the host declares it, e.g. <c>ShowcaseAppDatabase</c>.</param>
/// <param name="scopes">Where a probe's unit is resolved: each check opens a scope and disposes it, connection included.</param>
/// <param name="probe">
///     Resolves the unit from the scope and asks the database. False or an exception: unreachable.
/// </param>
/// <remarks>
///     The report names the database and, on failure, the type of the exception, never its message: a provider's message can carry
///     the server's address or the user, and a health endpoint is read by whoever can reach it.
/// </remarks>
public sealed class DatabaseHealthContributor(
    string database,
    IServiceScopeFactory scopes,
    Func<IServiceProvider, CancellationToken, Task<bool>> probe) : IHostHealthContributor
{
    /// <summary>How long a database has to answer before it is reported unreachable. Default: 5 seconds.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public string Name { get; } = "Database." + database;

    /// <inheritdoc />
    public string? Category => "Database";

    /// <inheritdoc />
    public HealthContributorMode Mode => HealthContributorMode.Pull;

    /// <inheritdoc />
    public async Task<ContributorHealthReport> CheckAsync(CancellationToken ct = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Timeout);
        var watch = Stopwatch.StartNew();

        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                return await probe(scope.ServiceProvider, deadline.Token).ConfigureAwait(false)
                    ? ContributorHealthReport.Healthy($"Database '{database}' answered in {watch.ElapsedMilliseconds} ms")
                    : ContributorHealthReport.Unhealthy($"Database '{database}' is unreachable");
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ContributorHealthReport.Unhealthy($"Database '{database}' did not answer within {Timeout.TotalSeconds:0.#} s");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ContributorHealthReport.Unhealthy($"Database '{database}' is unreachable ({ex.GetType().Name})");
        }
    }
}
