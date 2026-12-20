using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Documents;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     The report queries of an <c>[EnableReportQueries]</c> boundary the documents engine serves. Called by the boundary's generated
///     <c>Add{Boundary}Persistence</c>; the collection is in the boundary's <c>{Boundary}DocSchema</c>.
/// </summary>
public static class DocReportQueriesExtensions
{
    /// <summary>The report queries of <typeparamref name="TBoundary" />, stored and run over its session.</summary>
    public static IServiceCollection AddDocReportQueries<TBoundary>(this IServiceCollection services)
        => services.AddReportQueries<TBoundary>(
            sp => new DocReportQueryStore(sp.GetRequiredKeyedService<DocSession>(typeof(TBoundary))),
            sp => new DocReportRunner(sp.GetRequiredKeyedService<DocSession>(typeof(TBoundary))));
}
