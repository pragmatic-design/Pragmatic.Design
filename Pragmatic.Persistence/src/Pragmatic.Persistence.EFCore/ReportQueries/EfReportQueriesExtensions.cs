using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.ReportQueries;

namespace Pragmatic.Persistence.EFCore.ReportQueries;

/// <summary>
///     The report queries of an <see cref="EnableReportQueriesAttribute" /> boundary EF Core persists. Called by the boundary's generated
///     registration; its generated context maps the table (<see cref="ReportQueryRecordConfiguration" />).
/// </summary>
public static class EfReportQueriesExtensions
{
    /// <summary>The report queries of <typeparamref name="TBoundary" />, kept in its context and run over its repositories.</summary>
    public static IServiceCollection AddEfReportQueries<TBoundary>(this IServiceCollection services)
        => services.AddReportQueries<TBoundary>(
            sp => new EfReportQueryStore(sp.GetRequiredKeyedService<DbContext>(typeof(TBoundary))),
            sp => new EfReportRunner(sp));
}
