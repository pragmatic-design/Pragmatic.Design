namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Lets the administrators of the boundary that carries it write queries as data — a count by status, a sum by month — for dashboards, and
///     keeps them in the boundary's database (<c>__ReportQueries</c>), with the routes that list, save, publish, run and delete them under
///     <c>/api/{boundary}/reports</c>.
/// </summary>
/// <remarks>
///     <para>
///         A query is never SQL. It names one entity, filters, groups (a date by year, month or day), aggregates (count, sum, min, max,
///         average), an ordering and a limit, over the members the entity offers with <see cref="ReportableAttribute" />. The framework translates
///         it, on EF Core and on the engines, so the tenant's filter, the visibility rules and the caller's permissions apply as to any query of
///         the entity. SQL an administrator typed would bypass all three, and the guard around it would be one function away from failing.
///     </para>
///     <para>
///         A query is edited as a draft (<c>{boundary}.reports.edit</c>) and published (<c>{boundary}.reports.publish</c>). Publishing fixes
///         the result's columns and their types, so a widget reading the published query does not break when the draft is edited again; the
///         published query is what <c>{boundary}.reports.run</c> runs. A run stops at the tenant's limits (<see cref="ReportQueryLimits" />).
///     </para>
///     <para>
///         The table is mapped on EF Core, and on the Sql and documents engines through Pragmatic.Persistence.ReportQueries.Engines.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EnableReportQueriesAttribute : Attribute;
