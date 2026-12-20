using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Registers an <see cref="EnableReportQueriesAttribute" /> boundary's report queries: its store and runner keyed by the boundary, and
///     <see cref="ReportQueries{TBoundary}" />. Called by each engine's registration, which the boundary's generated registration calls.
/// </summary>
public static class ReportQueriesServiceCollectionExtensions
{
    /// <summary>The report queries of <typeparamref name="TBoundary" />, kept by <paramref name="store" /> and run by <paramref name="runner" />, once per scope.</summary>
    public static IServiceCollection AddReportQueries<TBoundary>(
        this IServiceCollection services, Func<IServiceProvider, IReportQueryStore> store, Func<IServiceProvider, IReportRunner> runner)
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(store);
        Ensure.Ensure.ThrowIfNull(runner);
        services.TryAddKeyedScoped(typeof(TBoundary), (sp, _) => store(sp));
        services.TryAddKeyedScoped(typeof(TBoundary), (sp, _) => runner(sp));
        services.TryAddScoped<ReportQueries<TBoundary>>();
        return services;
    }
}
