using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Sql;

namespace Pragmatic.Persistence.ReportQueries.Engines.Sql;

/// <summary>
///     The report queries of an <c>[EnableReportQueries]</c> boundary the Sql engine serves. Called by the boundary's generated
///     <c>Add{Boundary}Persistence</c>; the table is in the database's schema, with the boundary's.
/// </summary>
public static class SqlReportQueriesExtensions
{
    /// <summary>The report queries of <typeparamref name="TBoundary" />, stored and run over its session.</summary>
    public static IServiceCollection AddSqlReportQueries<TBoundary>(this IServiceCollection services)
        => services.AddReportQueries<TBoundary>(
            sp => new SqlReportQueryStore(sp.GetRequiredKeyedService<SqlSession>(typeof(TBoundary))),
            sp => new SqlReportRunner(sp.GetRequiredKeyedService<SqlSession>(typeof(TBoundary))));
}
